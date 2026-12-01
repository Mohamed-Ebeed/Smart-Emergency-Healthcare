
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartEmergency.Application.Common.Interfaces;
using SmartEmergency.Application.Hospitals.DTOs;
using SmartEmergency.Application.Hospitals.Interfaces;
using SmartEmergency.Application.Notifications.Interfaces;
using SmartEmergency.Application.Patients.Services;
using SmartEmergency.Domain.Entities;
using SmartEmergency.Domain.Enums;

namespace SmartEmergency.Application.Hospitals.Services;

public class AmbulanceService : IAmbulanceService
{
    private readonly IAppDbContext _db;
    private readonly IRealtimeNotifier _realtime;
    private readonly ILogger<AmbulanceService> _logger;

    public AmbulanceService(
        IAppDbContext db,
        IRealtimeNotifier realtime,
        ILogger<AmbulanceService> logger)
    {
        _db = db;
        _realtime = realtime;
        _logger = logger;
    }

    public async Task<AmbulanceDto> CreateAsync(
        CreateAmbulanceDto dto,
        CancellationToken ct = default)
    {
        ValidationHelper.Validate(dto);

        var hospital = await _db.Hospitals
            .AsNoTracking()
            .Where(h => h.HospitalId == dto.HospitalId)
            .Select(h => new { h.IsActive })
            .FirstOrDefaultAsync(ct);

        if (hospital is null)
            throw new InvalidOperationException("Hospital not found.");

        if (!hospital.IsActive)
            throw new InvalidOperationException(
                "Can't add an ambulance to an inactive hospital.");

        var vehicleNumber = dto.VehicleNumber.Trim();

        var numberUsed = await _db.Ambulances
            .AnyAsync(a => a.VehicleNumber == vehicleNumber, ct);

        if (numberUsed)
            throw new InvalidOperationException(
                "Vehicle number is already used.");

        var ambulance = new Ambulance
        {
            HospitalId = dto.HospitalId,
            VehicleNumber = vehicleNumber,
            AmbulanceStatus = AmbulanceStatus.Available
        };

        _db.Ambulances.Add(ambulance);

        await _db.SaveChangesAsync(ct);

        return ToDto(ambulance);
    }

    public async Task<AmbulanceDto?> UpdateAsync(
        int ambulanceId,
        UpdateAmbulanceDto dto,
        CancellationToken ct = default)
    {
        ValidationHelper.Validate(dto);

        var ambulance = await _db.Ambulances
            .FirstOrDefaultAsync(
                a => a.AmbulanceId == ambulanceId, ct);

        if (ambulance is null)
            return null;

        var vehicleNumber = dto.VehicleNumber.Trim();

        var numberUsed = await _db.Ambulances
            .AnyAsync(
                a => a.VehicleNumber == vehicleNumber &&
                     a.AmbulanceId != ambulanceId,
                ct);

        if (numberUsed)
            throw new InvalidOperationException(
                "Vehicle number is already used.");

        ambulance.VehicleNumber = vehicleNumber;

        await _db.SaveChangesAsync(ct);

        return ToDto(ambulance);
    }

    public Task<AmbulanceDto?> GetByIdAsync(
        int ambulanceId,
        CancellationToken ct = default) =>
        _db.Ambulances
            .AsNoTracking()
            .Where(a => a.AmbulanceId == ambulanceId)
            .Select(a => new AmbulanceDto
            {
                AmbulanceId = a.AmbulanceId,
                HospitalId = a.HospitalId,
                VehicleNumber = a.VehicleNumber,
                AmbulanceStatus = a.AmbulanceStatus,
                LastKnownLatitude = a.LastKnownLatitude,
                LastKnownLongitude = a.LastKnownLongitude
            })
            .FirstOrDefaultAsync(ct);

    public Task<List<AmbulanceDto>> GetByHospitalAsync(
        int hospitalId,
        CancellationToken ct = default) =>
        _db.Ambulances
            .AsNoTracking()
            .Where(a => a.HospitalId == hospitalId)
            .OrderBy(a => a.VehicleNumber)
            .Select(a => new AmbulanceDto
            {
                AmbulanceId = a.AmbulanceId,
                HospitalId = a.HospitalId,
                VehicleNumber = a.VehicleNumber,
                AmbulanceStatus = a.AmbulanceStatus,
                LastKnownLatitude = a.LastKnownLatitude,
                LastKnownLongitude = a.LastKnownLongitude
            })
            .ToListAsync(ct);

    public async Task<bool> SetActiveAsync(
        int ambulanceId,
        bool isActive,
        CancellationToken ct = default)
    {
        var ambulance = await _db.Ambulances
            .FirstOrDefaultAsync(
                a => a.AmbulanceId == ambulanceId, ct);

        if (ambulance is null)
            return false;

        if (isActive)
        {
            if (ambulance.AmbulanceStatus != AmbulanceStatus.Offline)
                return true;

            ambulance.AmbulanceStatus = AmbulanceStatus.Available;
        }
        else
        {
            var hasActiveAssignment =
                await HasActiveAssignmentAsync(ambulanceId, ct);

            if (hasActiveAssignment ||
                ambulance.AmbulanceStatus == AmbulanceStatus.Busy)
            {
                throw new InvalidOperationException(
                    "Ambulance is assigned to an active emergency and cannot be deactivated.");
            }

            if (ambulance.AmbulanceStatus == AmbulanceStatus.Offline)
                return true;

            ambulance.AmbulanceStatus = AmbulanceStatus.Offline;
        }

        AddStatusHistory(
            ambulance,
            ambulance.AmbulanceStatus,
            isActive
                ? "Ambulance activated"
                : "Ambulance deactivated");

        await _db.SaveChangesAsync(ct);

        await TryPushLiveAsync(ambulance);

        return true;
    }

    public async Task<bool> ChangeStatusAsync(
        int ambulanceId,
        AmbulanceStatus status,
        CancellationToken ct = default)
    {
        if (!Enum.IsDefined(status))
            throw new InvalidOperationException(
                "Invalid ambulance status.");

        if (status == AmbulanceStatus.Busy)
            throw new InvalidOperationException(
                "Busy status can only be set through an ambulance assignment.");

        var ambulance = await _db.Ambulances
            .FirstOrDefaultAsync(
                a => a.AmbulanceId == ambulanceId, ct);

        if (ambulance is null)
            return false;

        var hasActiveAssignment =
            await HasActiveAssignmentAsync(ambulanceId, ct);

        if (hasActiveAssignment ||
            ambulance.AmbulanceStatus == AmbulanceStatus.Busy)
        {
            throw new InvalidOperationException(
                "Ambulance is busy or has an active assignment. Its status cannot be changed manually.");
        }

        if (ambulance.AmbulanceStatus == status)
            return true;

        ambulance.AmbulanceStatus = status;

        AddStatusHistory(
            ambulance,
            status,
            "Ambulance status changed");

        await _db.SaveChangesAsync(ct);

        await TryPushLiveAsync(ambulance);

        return true;
    }

    public async Task<bool> UpdateLocationAsync(
        int ambulanceId,
        UpdateAmbulanceLocationDto dto,
        CancellationToken ct = default)
    {
        ValidationHelper.Validate(dto);

        var ambulance = await _db.Ambulances
            .FirstOrDefaultAsync(
                a => a.AmbulanceId == ambulanceId, ct);

        if (ambulance is null)
            return false;

        ambulance.LastKnownLatitude = dto.Latitude;
        ambulance.LastKnownLongitude = dto.Longitude;

        var activeRequestId = await _db.AmbulanceAssignments
            .Where(a => a.AmbulanceId == ambulanceId &&
                        a.CompletedAt == null &&
                        a.AssignmentStatus == AssignmentStatus.Accepted)
            .Select(a => (long?)a.EmergencyRequestId)
            .FirstOrDefaultAsync(ct);

        _db.AmbulanceLocationHistories.Add(new AmbulanceLocationHistory
        {
            AmbulanceId = ambulanceId,
            EmergencyRequestId = activeRequestId,
            Latitude = dto.Latitude,
            Longitude = dto.Longitude,
            RecordedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);

        await TryPushLiveAsync(ambulance);

        return true;
    }

    public Task<bool> IsAssignedToActiveParamedicAsync(
        int ambulanceId,
        string paramedicUserId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(paramedicUserId))
            return Task.FromResult(false);

        return _db.AmbulanceAssignments.AnyAsync(
            a => a.AmbulanceId == ambulanceId &&
                 a.Paramedic.UserId == paramedicUserId &&
                 a.Paramedic.IsActive &&
                 a.CompletedAt == null &&
                 a.AssignmentStatus == AssignmentStatus.Accepted,
            ct);
    }

    private Task<bool> HasActiveAssignmentAsync(
        int ambulanceId,
        CancellationToken ct)
    {
        return _db.AmbulanceAssignments.AnyAsync(
            a => a.AmbulanceId == ambulanceId &&
                 a.CompletedAt == null &&
                 a.AssignmentStatus == AssignmentStatus.Accepted,
            ct);
    }

    private void AddStatusHistory(
        Ambulance ambulance,
        AmbulanceStatus status,
        string notes)
    {
        _db.AmbulanceStatusHistories.Add(
            new AmbulanceStatusHistory
            {
                AmbulanceId = ambulance.AmbulanceId,
                Status = status,
                ChangedAt = DateTime.UtcNow,
                Notes = notes
            });
    }

    private async Task TryPushLiveAsync(Ambulance ambulance)
    {
        try
        {
            await PushLiveAsync(
                ambulance,
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to publish live update for ambulance {AmbulanceId}. Database changes were already saved.",
                ambulance.AmbulanceId);
        }
    }

    private async Task PushLiveAsync(
        Ambulance ambulance,
        CancellationToken ct)
    {
        var activeRequestId = await _db.AmbulanceAssignments
            .Where(a =>
                a.AmbulanceId == ambulance.AmbulanceId &&
                a.CompletedAt == null &&
                a.AssignmentStatus == AssignmentStatus.Accepted)
            .OrderByDescending(a => a.AssignedAt)
            .Select(a => (long?)a.EmergencyRequestId)
            .FirstOrDefaultAsync(ct);

        await _realtime.AmbulanceChangedAsync(
            ambulance.AmbulanceId,
            ambulance.HospitalId,
            ambulance.AmbulanceStatus,
            ambulance.LastKnownLatitude,
            ambulance.LastKnownLongitude,
            activeRequestId,
            ct);
    }

    private static AmbulanceDto ToDto(Ambulance a) => new()
    {
        AmbulanceId = a.AmbulanceId,
        HospitalId = a.HospitalId,
        VehicleNumber = a.VehicleNumber,
        AmbulanceStatus = a.AmbulanceStatus,
        LastKnownLatitude = a.LastKnownLatitude,
        LastKnownLongitude = a.LastKnownLongitude
    };
}
