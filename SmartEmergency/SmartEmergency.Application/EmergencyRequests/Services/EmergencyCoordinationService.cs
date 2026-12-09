
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartEmergency.Application.Common.Interfaces;
using SmartEmergency.Application.Common.Models;
using SmartEmergency.Application.EmergencyRequests.DTOs;
using SmartEmergency.Application.EmergencyRequests.Interfaces;
using SmartEmergency.Application.Notifications.Interfaces;
using SmartEmergency.Application.Patients.Services;
using SmartEmergency.Domain.Common;
using SmartEmergency.Domain.Entities;
using SmartEmergency.Domain.Enums;
using SmartEmergency.Domain.Rules;

namespace SmartEmergency.Application.EmergencyRequests.Services;

public class EmergencyCoordinationService : IEmergencyCoordinationService
{
    private readonly IAppDbContext _db;
    private readonly INotificationService _notifications;
    private readonly IRealtimeNotifier _realtime;
    private readonly ILogger<EmergencyCoordinationService> _logger;

    public EmergencyCoordinationService(
        IAppDbContext db,
        INotificationService notifications,
        IRealtimeNotifier realtime,
        ILogger<EmergencyCoordinationService> logger)
    {
        _db = db;
        _notifications = notifications;
        _realtime = realtime;
        _logger = logger;
    }

    public async Task<PagedResult<EmergencyRequestDto>> SearchAsync(
        EmergencyRequestFilterDto filter,
        CancellationToken ct = default)
    {
        ValidationHelper.Validate(filter);

        var query = _db.EmergencyRequests.AsNoTracking().AsQueryable();

        if (filter.Status is { } status)
            query = query.Where(r => r.CurrentStatus == status);

        if (filter.Priority is { } priority)
            query = query.Where(r => r.Priority == priority);

        if (filter.FromDate is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue);
            query = query.Where(r => r.CreatedAt >= start);
        }

        if (filter.ToDate is { } to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
            query = query.Where(r => r.CreatedAt < end);
        }

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(r => new EmergencyRequestDto
            {
                EmergencyRequestId = r.EmergencyRequestId,
                PatientId = r.PatientId,
                EmergencyTypeId = r.EmergencyTypeId,
                EmergencyTypeName = r.EmergencyType != null
                    ? r.EmergencyType.Name
                    : null,
                Description = r.Description,
                Latitude = r.Latitude,
                Longitude = r.Longitude,
                AddressText = r.AddressText,
                Priority = r.Priority,
                CurrentStatus = r.CurrentStatus,
                CreatedAt = r.CreatedAt,
                PickedUpAt = r.PickedUpAt,
                ArrivedAtHospitalAt = r.ArrivedAtHospitalAt,
                ClosedAt = r.ClosedAt
            })
            .ToListAsync(ct);

        return new PagedResult<EmergencyRequestDto>
        {
            Items = items,
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize,
            TotalCount = total
        };
    }

    public async Task<List<CaseStatusHistoryDto>> GetStatusHistoryAsync(
        long requestId,
        string userId,
        string userRole,
        CancellationToken ct = default)
    {
        await EnsureCanViewRequestAsync(requestId, userId, userRole, ct);

        return await _db.CaseStatusHistories
            .AsNoTracking()
            .Where(h => h.EmergencyRequestId == requestId)
            .OrderBy(h => h.ChangedAt)
            .Select(h => new CaseStatusHistoryDto
            {
                CaseStatusHistoryId = h.CaseStatusHistoryId,
                Status = h.Status,
                ChangedByUserId = h.ChangedByUserId,
                Notes = h.Notes,
                ChangedAt = h.ChangedAt
            })
            .ToListAsync(ct);
    }

    public async Task<HospitalAssignmentDto> SendToHospitalAsync(
        long requestId,
        SendToHospitalDto dto,
        string operatorUserId,
        CancellationToken ct = default)
    {
        ValidationHelper.Validate(dto);

        var request = await _db.EmergencyRequests
            .FirstOrDefaultAsync(
                r => r.EmergencyRequestId == requestId, ct)
            ?? throw new KeyNotFoundException(
                "Emergency request not found.");

        if (request.CurrentStatus != RequestStatus.Confirmed &&
            request.CurrentStatus != RequestStatus.SentToHospital)
        {
            throw new InvalidOperationException(
                "Only confirmed requests can be sent to a hospital.");
        }

        var hospital = await _db.Hospitals
            .AsNoTracking()
            .FirstOrDefaultAsync(
                h => h.HospitalId == dto.HospitalId, ct)
            ?? throw new KeyNotFoundException("Hospital not found.");

        if (!hospital.IsActive)
            throw new InvalidOperationException(
                "This hospital is not active.");

        var hasOpen = await _db.EmergencyHospitalAssignments.AnyAsync(a =>
            a.EmergencyRequestId == requestId &&
            (a.AssignmentStatus == AssignmentStatus.Pending ||
             a.AssignmentStatus == AssignmentStatus.Accepted), ct);

        if (hasOpen)
        {
            throw new InvalidOperationException(
                "This request is already waiting for or accepted by a hospital.");
        }

        var rejectedBefore = await _db.EmergencyHospitalAssignments.AnyAsync(a =>
            a.EmergencyRequestId == requestId &&
            a.HospitalId == dto.HospitalId &&
            a.AssignmentStatus == AssignmentStatus.Rejected, ct);

        if (rejectedBefore)
        {
            throw new InvalidOperationException(
                "This hospital already rejected the request.");
        }

        var assignment = new EmergencyHospitalAssignment
        {
            EmergencyRequestId = requestId,
            HospitalId = hospital.HospitalId,
            AssignedByOperatorId = operatorUserId,
            AssignmentStatus = AssignmentStatus.Pending,
            AssignedAt = DateTime.UtcNow
        };

        _db.EmergencyHospitalAssignments.Add(assignment);

        var statusChanged =
            request.CurrentStatus != RequestStatus.SentToHospital;

        AddStatusChange(
            request,
            RequestStatus.SentToHospital,
            operatorUserId,
            $"Sent to {hospital.Name}");

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            var message = ex.GetBaseException().Message;

            if (message.Contains(
                "IX_EmergencyHospitalAssignments_ActiveEmergencyRequestId",
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "This request is already waiting for or accepted by a hospital.",
                    ex);
            }

            throw;
        }

        // Post-commit actions must not fail the operation
        // because the database changes have already been saved.
        if (statusChanged)
        {
            await TryPostCommitActionAsync(
                () => _notifications.NotifyEmergencyRequestStatusChangedAsync(
                    requestId, ct),
                $"Notify status changed for emergency request {requestId}");

            await TryPostCommitActionAsync(
                () => _realtime.RequestStatusChangedAsync(
                    requestId,
                    RequestStatus.SentToHospital,
                    ct),
                $"Publish status change for emergency request {requestId}");
        }

        await TryPostCommitActionAsync(
            () => _realtime.HospitalAssignmentChangedAsync(
                hospital.HospitalId,
                requestId,
                assignment.EmergencyHospitalAssignmentId,
                assignment.AssignmentStatus,
                ct),
            $"Publish hospital assignment {assignment.EmergencyHospitalAssignmentId}");

        return await GetHospitalAssignmentAsync(
            assignment.EmergencyHospitalAssignmentId, ct);
    }

    public async Task<HospitalAssignmentDto> RespondToHospitalAssignmentAsync(
        long assignmentId,
        HospitalResponseDto dto,
        string userId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        ValidationHelper.Validate(dto);

        var assignment = await _db.EmergencyHospitalAssignments
            .Include(a => a.EmergencyRequest)
            .Include(a => a.Hospital)
            .FirstOrDefaultAsync(
                a => a.EmergencyHospitalAssignmentId == assignmentId, ct)
            ?? throw new KeyNotFoundException(
                "Hospital assignment not found.");

        if (!isAdmin)
        {
            var staffHospitalId = await _db.HospitalStaffs
                .Where(s => s.UserId == userId && s.IsActive)
                .Select(s => (int?)s.HospitalId)
                .FirstOrDefaultAsync(ct);

            if (staffHospitalId != assignment.HospitalId)
            {
                throw new UnauthorizedAccessException(
                    "You can only respond for your own hospital.");
            }
        }

        if (assignment.AssignmentStatus != AssignmentStatus.Pending)
        {
            throw new InvalidOperationException(
                "This assignment was already answered.");
        }

        if (RequestStatusTransitions.IsFinalStatus(
            assignment.EmergencyRequest.CurrentStatus))
        {
            throw new InvalidOperationException(
                "The emergency request is already closed.");
        }

        var accepted = dto.Accept!.Value;

        assignment.AssignmentStatus = accepted
            ? AssignmentStatus.Accepted
            : AssignmentStatus.Rejected;

        assignment.RespondedAt = DateTime.UtcNow;
        assignment.ResponseNotes = dto.Notes?.Trim();

        await _db.SaveChangesAsync(ct);

        // Protect the committed database operation from SignalR failures.
        await TryPostCommitActionAsync(
            () => _realtime.HospitalAssignmentChangedAsync(
                assignment.HospitalId,
                assignment.EmergencyRequestId,
                assignment.EmergencyHospitalAssignmentId,
                assignment.AssignmentStatus,
                ct),
            $"Publish hospital assignment {assignment.EmergencyHospitalAssignmentId}");

        return await GetHospitalAssignmentAsync(assignmentId, ct);
    }

    public async Task<List<HospitalAssignmentDto>> GetHospitalAssignmentsAsync(
        long requestId,
        string userId,
        string userRole,
        CancellationToken ct = default)
    {
        await EnsureCanViewRequestAsync(requestId, userId, userRole, ct);

        var query = _db.EmergencyHospitalAssignments
            .AsNoTracking()
            .Where(a => a.EmergencyRequestId == requestId);

        if (userRole == Roles.HospitalStaff)
        {
            var hospitalId =
                await GetHospitalStaffHospitalIdAsync(userId, ct);

            query = query.Where(a => a.HospitalId == hospitalId);
        }

        return await query
            .OrderBy(a => a.AssignedAt)
            .Select(ToHospitalAssignmentDto)
            .ToListAsync(ct);
    }

    public async Task<List<HospitalAssignmentDto>> GetMyHospitalAssignmentsAsync(
        string hospitalStaffUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(hospitalStaffUserId))
            throw new ArgumentException("Hospital staff user ID is required.");

        var hospitalId = await GetHospitalStaffHospitalIdAsync(
            hospitalStaffUserId, ct);

        return await _db.EmergencyHospitalAssignments
            .AsNoTracking()
            .Where(a => a.HospitalId == hospitalId)
            .OrderByDescending(a => a.AssignedAt)
            .Select(ToHospitalAssignmentDto)
            .ToListAsync(ct);
    }

    public async Task CancelHospitalAssignmentAsync(
        long assignmentId,
        CancellationToken ct = default)
    {
        var assignment = await _db.EmergencyHospitalAssignments
            .Include(a => a.EmergencyRequest)
            .FirstOrDefaultAsync(a => a.EmergencyHospitalAssignmentId == assignmentId, ct)
            ?? throw new KeyNotFoundException("Hospital assignment not found.");

        if (assignment.AssignmentStatus is not (AssignmentStatus.Pending or AssignmentStatus.Accepted))
            throw new InvalidOperationException("Only pending or accepted hospital assignments can be cancelled.");

        var hasActiveAmbulance = await _db.AmbulanceAssignments.AnyAsync(a =>
            a.EmergencyRequestId == assignment.EmergencyRequestId &&
            a.CompletedAt == null &&
            a.AssignmentStatus == AssignmentStatus.Accepted, ct);
        if (hasActiveAmbulance)
            throw new InvalidOperationException("The hospital assignment cannot be cancelled while an ambulance is actively assigned.");

        assignment.AssignmentStatus = AssignmentStatus.Cancelled;
        assignment.RespondedAt = DateTime.UtcNow;
        assignment.ResponseNotes = "Cancelled by emergency operator.";
        await _db.SaveChangesAsync(ct);

        await TryPostCommitActionAsync(
            () => _realtime.HospitalAssignmentChangedAsync(
                assignment.HospitalId,
                assignment.EmergencyRequestId,
                assignment.EmergencyHospitalAssignmentId,
                assignment.AssignmentStatus,
                ct),
            $"Publish cancelled hospital assignment {assignment.EmergencyHospitalAssignmentId}");
    }

    public async Task<NextHospitalDto> GetNextHospitalAsync(
        long requestId,
        CancellationToken ct = default)
    {
        var request = await _db.EmergencyRequests
            .AsNoTracking()
            .Where(r => r.EmergencyRequestId == requestId)
            .Select(r => new { r.Latitude, r.Longitude, r.CurrentStatus })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(
                "Emergency request not found.");

        // Only for requests still looking for a hospital
        // (not closed / cancelled / already accepted).
        if (request.CurrentStatus != RequestStatus.Confirmed &&
            request.CurrentStatus != RequestStatus.SentToHospital)
        {
            throw new InvalidOperationException(
                $"Can't look for a hospital when the request is {request.CurrentStatus}.");
        }

        var alreadyAccepted = await _db.EmergencyHospitalAssignments
            .AnyAsync(a =>
                a.EmergencyRequestId == requestId &&
                a.AssignmentStatus == AssignmentStatus.Accepted, ct);

        if (alreadyAccepted)
        {
            throw new InvalidOperationException(
                "A hospital already accepted this request.");
        }

        var triedHospitalIds = await _db.EmergencyHospitalAssignments
            .Where(a => a.EmergencyRequestId == requestId)
            .Select(a => a.HospitalId)
            .ToListAsync(ct);

        var candidates = await _db.Hospitals
            .AsNoTracking()
            .Where(h => h.IsActive &&
                        !triedHospitalIds.Contains(h.HospitalId))
            .Select(h => new
            {
                h.HospitalId,
                h.Name,
                h.Address,
                h.Latitude,
                h.Longitude,
                AvailableBeds = _db.HospitalBeds.Count(b =>
                    b.Department.HospitalId == h.HospitalId &&
                    b.Department.IsActive &&
                    b.BedStatus == BedStatus.Available)
            })
            .ToListAsync(ct);

        var best = candidates
            .Select(h => new NextHospitalDto
            {
                HospitalId = h.HospitalId,
                Name = h.Name,
                Address = h.Address,
                AvailableBeds = h.AvailableBeds,
                DistanceKm = DistanceKm(
                    request.Latitude,
                    request.Longitude,
                    h.Latitude,
                    h.Longitude)
            })
            .OrderByDescending(h => h.AvailableBeds > 0)
            .ThenBy(h => h.DistanceKm ?? double.MaxValue)
            .ThenBy(h => h.Name)
            .FirstOrDefault();

        return best ?? throw new KeyNotFoundException(
            "No other suitable hospital was found.");
    }

    public async Task<HospitalAssignmentDto> SendToNextHospitalAsync(
        long requestId,
        string operatorUserId,
        CancellationToken ct = default)
    {
        var next = await GetNextHospitalAsync(requestId, ct);

        return await SendToHospitalAsync(
            requestId,
            new SendToHospitalDto
            {
                HospitalId = next.HospitalId
            },
            operatorUserId,
            ct);
    }

    public async Task<AmbulanceAssignmentDto> AssignAmbulanceAsync(
        long requestId,
        AssignAmbulanceDto dto,
        string userId,
        bool isAdmin,
        CancellationToken ct = default)
    {
        var request = await _db.EmergencyRequests
            .FirstOrDefaultAsync(
                r => r.EmergencyRequestId == requestId, ct)
            ?? throw new KeyNotFoundException(
                "Emergency request not found.");

        if (request.CurrentStatus != RequestStatus.SentToHospital)
        {
            throw new InvalidOperationException(
                "An ambulance can be assigned only when the request is sent to a hospital.");
        }

        var acceptedHospitalId =
            await _db.EmergencyHospitalAssignments
                .Where(a =>
                    a.EmergencyRequestId == requestId &&
                    a.AssignmentStatus == AssignmentStatus.Accepted)
                .Select(a => (int?)a.HospitalId)
                .FirstOrDefaultAsync(ct);

        if (acceptedHospitalId is null)
        {
            throw new InvalidOperationException(
                "A hospital must accept the request before assigning an ambulance.");
        }

        // Only staff belonging to the accepted hospital can assign.
        // Admin is allowed to assign regardless of hospital.
        if (!isAdmin)
        {
            var staffHospitalId =
                await GetHospitalStaffHospitalIdAsync(userId, ct);

            if (staffHospitalId != acceptedHospitalId.Value)
            {
                throw new UnauthorizedAccessException(
                    "You can only assign an ambulance for your own hospital.");
            }
        }

        ValidationHelper.Validate(dto);

        var requestHasActiveAssignment =
            await _db.AmbulanceAssignments.AnyAsync(a =>
                a.EmergencyRequestId == requestId &&
                a.CompletedAt == null &&
                a.AssignmentStatus == AssignmentStatus.Accepted, ct);

        if (requestHasActiveAssignment)
        {
            throw new InvalidOperationException(
                "This emergency request already has an active ambulance assignment.");
        }

        var ambulance = await _db.Ambulances
            .FirstOrDefaultAsync(
                a => a.AmbulanceId == dto.AmbulanceId, ct)
            ?? throw new KeyNotFoundException("Ambulance not found.");

        if (ambulance.AmbulanceStatus != AmbulanceStatus.Available)
        {
            throw new InvalidOperationException(
                "This ambulance is not available now.");
        }

        if (ambulance.HospitalId != acceptedHospitalId.Value)
        {
            throw new InvalidOperationException(
                "Ambulance must belong to the hospital that accepted this request.");
        }

        var ambulanceHasActiveAssignment =
            await _db.AmbulanceAssignments.AnyAsync(a =>
                a.AmbulanceId == ambulance.AmbulanceId &&
                a.CompletedAt == null &&
                a.AssignmentStatus == AssignmentStatus.Accepted, ct);

        if (ambulanceHasActiveAssignment)
        {
            throw new InvalidOperationException(
                "This ambulance already has an active assignment.");
        }

        var paramedic = await _db.Paramedics
            .FirstOrDefaultAsync(
                p => p.ParamedicId == dto.ParamedicId, ct)
            ?? throw new KeyNotFoundException("Paramedic not found.");

        if (!paramedic.IsActive || !paramedic.IsAvailable)
        {
            throw new InvalidOperationException(
                "This paramedic is not available now.");
        }

        if (paramedic.HospitalId != ambulance.HospitalId)
        {
            throw new InvalidOperationException(
                "Paramedic and ambulance must belong to the same hospital.");
        }

        var paramedicHasActiveAssignment =
            await _db.AmbulanceAssignments.AnyAsync(a =>
                a.ParamedicId == paramedic.ParamedicId &&
                a.CompletedAt == null &&
                a.AssignmentStatus == AssignmentStatus.Accepted, ct);

        if (paramedicHasActiveAssignment)
        {
            throw new InvalidOperationException(
                "This paramedic already has an active assignment.");
        }

        var now = DateTime.UtcNow;

        var assignment = new AmbulanceAssignment
        {
            EmergencyRequestId = requestId,
            AmbulanceId = ambulance.AmbulanceId,
            ParamedicId = paramedic.ParamedicId,
            AssignedByUserId = userId,
            AssignmentStatus = AssignmentStatus.Accepted,
            AssignedAt = now
        };

        _db.AmbulanceAssignments.Add(assignment);

        ambulance.AmbulanceStatus = AmbulanceStatus.Busy;

        _db.AmbulanceStatusHistories.Add(new AmbulanceStatusHistory
        {
            AmbulanceId = ambulance.AmbulanceId,
            Status = AmbulanceStatus.Busy,
            ChangedAt = now,
            Notes = $"Assigned to emergency request {requestId}"
        });

        paramedic.IsAvailable = false;

        AddStatusChange(
            request,
            RequestStatus.AmbulanceAssigned,
            userId,
            $"Ambulance {ambulance.VehicleNumber} assigned");

        await _db.SaveChangesAsync(ct);

        // Post-commit actions must not fail the operation
        // because the database changes have already been saved.
        await TryPostCommitActionAsync(
            () => _notifications.NotifyEmergencyRequestStatusChangedAsync(
                requestId, ct),
            $"Notify status changed for emergency request {requestId}");

        await TryPostCommitActionAsync(
            () => _realtime.RequestStatusChangedAsync(
                requestId,
                RequestStatus.AmbulanceAssigned,
                ct),
            $"Publish status change for emergency request {requestId}");

        await TryPostCommitActionAsync(
            () => _realtime.AmbulanceChangedAsync(
                ambulance.AmbulanceId,
                ambulance.HospitalId,
                ambulance.AmbulanceStatus,
                ambulance.LastKnownLatitude,
                ambulance.LastKnownLongitude,
                requestId,
                ct),
            $"Publish ambulance {ambulance.AmbulanceId} update");

        return await GetAmbulanceAssignmentAsync(
            assignment.AmbulanceAssignmentId,
            userId,
            isAdmin ? Roles.Admin : Roles.HospitalStaff,
            ct);
    }

    public async Task<List<AmbulanceAssignmentDto>> GetAmbulanceAssignmentsAsync(
        long requestId,
        string userId,
        string userRole,
        CancellationToken ct = default)
    {
        await EnsureCanViewRequestAsync(requestId, userId, userRole, ct);

        var query = _db.AmbulanceAssignments
            .AsNoTracking()
            .Where(a => a.EmergencyRequestId == requestId);

        if (userRole == Roles.Paramedic)
        {
            query = query.Where(a => a.Paramedic.UserId == userId);
        }
        else if (userRole == Roles.HospitalStaff)
        {
            var hospitalId =
                await GetHospitalStaffHospitalIdAsync(userId, ct);

            query = query.Where(
                a => a.Ambulance.HospitalId == hospitalId);
        }

        return await query
            .OrderBy(a => a.AssignedAt)
            .Select(ToAmbulanceAssignmentDto)
            .ToListAsync(ct);
    }

    public async Task<AmbulanceAssignmentDto> GetAmbulanceAssignmentAsync(
        long assignmentId,
        string userId,
        string userRole,
        CancellationToken ct = default)
    {
        var assignment = await _db.AmbulanceAssignments
            .AsNoTracking()
            .Where(a => a.AmbulanceAssignmentId == assignmentId)
            .Select(a => new
            {
                a.EmergencyRequestId,
                ParamedicUserId = a.Paramedic.UserId,
                a.Ambulance.HospitalId
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(
                "Ambulance assignment not found.");

        await EnsureCanViewRequestAsync(
            assignment.EmergencyRequestId,
            userId,
            userRole,
            ct);

        if (userRole == Roles.Paramedic &&
            assignment.ParamedicUserId != userId)
        {
            throw new UnauthorizedAccessException(
                "You can only view your own ambulance assignments.");
        }

        if (userRole == Roles.HospitalStaff)
        {
            var hospitalId =
                await GetHospitalStaffHospitalIdAsync(userId, ct);

            if (assignment.HospitalId != hospitalId)
            {
                throw new UnauthorizedAccessException(
                    "You can only view assignments belonging to your hospital.");
            }
        }

        return await _db.AmbulanceAssignments
            .AsNoTracking()
            .Where(a => a.AmbulanceAssignmentId == assignmentId)
            .Select(ToAmbulanceAssignmentDto)
            .FirstAsync(ct);
    }

    public async Task<List<AmbulanceAssignmentDto>> GetMyAmbulanceAssignmentsAsync(
        string paramedicUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(paramedicUserId))
            throw new ArgumentException(
                "Paramedic user ID is required.");

        return await _db.AmbulanceAssignments
            .AsNoTracking()
            .Where(a =>
                a.Paramedic.UserId == paramedicUserId &&
                a.Paramedic.IsActive &&
                a.CompletedAt == null &&
                a.AssignmentStatus == AssignmentStatus.Accepted)
            .OrderByDescending(a => a.AssignedAt)
            .Select(ToAmbulanceAssignmentDto)
            .ToListAsync(ct);
    }

    public async Task<bool> HasActiveParamedicAssignmentForPatientAsync(
        int patientId,
        string paramedicUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(paramedicUserId))
            return false;

        return await _db.AmbulanceAssignments
            .AsNoTracking()
            .AnyAsync(a =>
                a.EmergencyRequest.PatientId == patientId &&
                a.Paramedic.UserId == paramedicUserId &&
                a.Paramedic.IsActive &&
                a.CompletedAt == null &&
                a.AssignmentStatus == AssignmentStatus.Accepted,
                ct);
    }

    public async Task EnsureCanViewRequestAsync(
        long requestId,
        string userId,
        string userRole,
        CancellationToken ct = default)
    {
        var request = await _db.EmergencyRequests
            .AsNoTracking()
            .Where(r => r.EmergencyRequestId == requestId)
            .Select(r => new
            {
                r.EmergencyRequestId,
                r.PatientId
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(
                "Emergency request not found.");

        if (userRole == Roles.Admin || userRole == Roles.Operator)
            return;

        bool allowed;

        switch (userRole)
        {
            case Roles.Patient:
                allowed = await _db.Patients.AnyAsync(
                    p => p.PatientId == request.PatientId &&
                         p.UserId == userId,
                    ct);
                break;

            case Roles.HospitalStaff:
                var hospitalId =
                    await GetHospitalStaffHospitalIdAsync(userId, ct);

                allowed = await _db.EmergencyHospitalAssignments.AnyAsync(
                    a => a.EmergencyRequestId == requestId &&
                         a.HospitalId == hospitalId,
                    ct);
                break;

            case Roles.Paramedic:
                allowed = await _db.AmbulanceAssignments.AnyAsync(
                    a => a.EmergencyRequestId == requestId &&
                         a.Paramedic.UserId == userId &&
                         a.Paramedic.IsActive &&
                         a.CompletedAt == null &&
                         a.AssignmentStatus == AssignmentStatus.Accepted,
                    ct);
                break;

            case Roles.Doctor:
                var doctorDepartmentId = await _db.Doctors
                    .Where(d => d.UserId == userId && d.IsActive)
                    .Select(d => (int?)d.DepartmentId)
                    .FirstOrDefaultAsync(ct);

                allowed = await _db.CaseDoctorAssignments.AnyAsync(
                    a => a.EmergencyRequestId == requestId &&
                         a.Doctor.UserId == userId &&
                         a.Doctor.IsActive &&
                         a.AssignmentStatus != AssignmentStatus.Cancelled &&
                         a.AssignmentStatus != AssignmentStatus.Rejected,
                    ct);

                if (!allowed && doctorDepartmentId.HasValue)
                {
                    allowed = await _db.CaseDepartmentAssignments.AnyAsync(
                        a => a.EmergencyRequestId == requestId &&
                             a.DepartmentId == doctorDepartmentId.Value &&
                             a.AssignmentStatus != AssignmentStatus.Cancelled &&
                             a.AssignmentStatus != AssignmentStatus.Rejected,
                        ct);
                }
                break;

            default:
                throw new UnauthorizedAccessException(
                    "You are not allowed to view this emergency request.");
        }

        if (!allowed)
        {
            throw new UnauthorizedAccessException(
                "You are not allowed to view this emergency request.");
        }
    }

    private async Task<int> GetHospitalStaffHospitalIdAsync(
        string userId,
        CancellationToken ct)
    {
        return await _db.HospitalStaffs
            .Where(s => s.UserId == userId && s.IsActive)
            .Select(s => (int?)s.HospitalId)
            .FirstOrDefaultAsync(ct)
            ?? throw new UnauthorizedAccessException(
                "No active hospital staff profile was found.");
    }

    private static readonly System.Linq.Expressions.Expression<
        Func<AmbulanceAssignment, AmbulanceAssignmentDto>>
        ToAmbulanceAssignmentDto =
            a => new AmbulanceAssignmentDto
            {
                AmbulanceAssignmentId = a.AmbulanceAssignmentId,
                EmergencyRequestId = a.EmergencyRequestId,
                AmbulanceId = a.AmbulanceId,
                VehicleNumber = a.Ambulance.VehicleNumber,
                ParamedicId = a.ParamedicId,
                ParamedicName = a.Paramedic.FullName,
                AssignedByUserId = a.AssignedByUserId,
                AssignmentStatus = a.AssignmentStatus,
                AssignedAt = a.AssignedAt,
                CompletedAt = a.CompletedAt
            };

    private async Task<HospitalAssignmentDto> GetHospitalAssignmentAsync(
        long assignmentId,
        CancellationToken ct) =>
        await _db.EmergencyHospitalAssignments
            .AsNoTracking()
            .Where(a =>
                a.EmergencyHospitalAssignmentId == assignmentId)
            .Select(ToHospitalAssignmentDto)
            .FirstAsync(ct);

    private static readonly System.Linq.Expressions.Expression<
        Func<EmergencyHospitalAssignment, HospitalAssignmentDto>>
        ToHospitalAssignmentDto =
            a => new HospitalAssignmentDto
            {
                EmergencyHospitalAssignmentId =
                    a.EmergencyHospitalAssignmentId,
                EmergencyRequestId = a.EmergencyRequestId,
                HospitalId = a.HospitalId,
                HospitalName = a.Hospital.Name,
                AssignmentStatus = a.AssignmentStatus,
                AssignedByOperatorId = a.AssignedByOperatorId,
                AssignedAt = a.AssignedAt,
                RespondedAt = a.RespondedAt,
                ResponseNotes = a.ResponseNotes
            };

    private async Task TryPostCommitActionAsync(
        Func<Task> action,
        string operation)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Post-commit operation failed: {Operation}. Database changes were already saved.",
                operation);
        }
    }

    private static double? DistanceKm(
        decimal? lat1,
        decimal? lon1,
        decimal? lat2,
        decimal? lon2)
    {
        if (lat1 is null || lon1 is null ||
            lat2 is null || lon2 is null)
        {
            return null;
        }

        const double earthRadiusKm = 6371;

        double ToRad(decimal deg) =>
            (double)deg * Math.PI / 180;

        var dLat = ToRad(lat2.Value - lat1.Value);
        var dLon = ToRad(lon2.Value - lon1.Value);

        var a =
            Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
            Math.Cos(ToRad(lat1.Value)) *
            Math.Cos(ToRad(lat2.Value)) *
            Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        return Math.Round(
            earthRadiusKm * 2 *
            Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a)), 2);
    }

    private void AddStatusChange(
        EmergencyRequest request,
        RequestStatus newStatus,
        string userId,
        string? notes)
    {
        if (request.CurrentStatus == newStatus)
            return;

        if (!RequestStatusTransitions.CanTransition(
            request.CurrentStatus, newStatus))
        {
            throw new InvalidOperationException(
                $"Can't change status from {request.CurrentStatus} to {newStatus}.");
        }

        request.CurrentStatus = newStatus;

        _db.CaseStatusHistories.Add(new CaseStatusHistory
        {
            EmergencyRequestId = request.EmergencyRequestId,
            Status = newStatus,
            ChangedByUserId = userId,
            Notes = notes,
            ChangedAt = DateTime.UtcNow
        });
    }
}
