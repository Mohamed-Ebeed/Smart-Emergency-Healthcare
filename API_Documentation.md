# API Documentation – Smart Emergency

Base URL (local): `https://localhost:7208`
Swagger UI: `https://localhost:7208/swagger`

## Authentication

Most endpoints need a JWT token.

1. Call `POST /api/auth/login` and copy the `token` from the response.
2. Send it in every request header:
   ```
   Authorization: Bearer <token>
   ```

In Swagger click **Authorize** and paste the token.

### Roles

| Role | Who |
|------|-----|
| `Patient` | Registers from the website |
| `Operator` | Reviews requests and sends them to hospitals |
| `HospitalStaff` | Accepts requests and assigns ambulances |
| `Paramedic` | Handles the mission on the ground |
| `Doctor` | Can view / edit medical data |
| `Admin` | Full access, creates staff users |

"Staff" in the tables below means: Operator, HospitalStaff, Paramedic, Doctor, Admin.

### Common responses

| Code | Meaning |
|------|---------|
| 200 / 201 | Success |
| 204 | Success, no body |
| 400 | Validation error |
| 401 | Not logged in / token missing or expired |
| 403 | Logged in but your role can't do this |
| 404 | Not found |
| 409 | Business rule broken (example: wrong status change) |

---

## 1. Auth – `/api/auth`

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| POST | `/api/auth/register` | Anyone | Register a new patient |
| POST | `/api/auth/login` | Anyone | Login, returns JWT token + user info |
| POST | `/api/auth/logout` | Logged in | Logout |
| POST | `/api/auth/users` | Admin | Create a staff user |
| GET | `/api/auth/users` | Admin | List all users |
| GET | `/api/auth/me` | Logged in | Info of the current user from the token |

**Register body**
```json
{
  "fullName": "Mona Ali",
  "email": "mona@example.com",
  "password": "Test@12345",
  "phoneNumber": "01012345678",
  "gender": 1,
  "dateOfBirth": "2000-05-10",
  "address": "Mansoura"
}
```

**Login body**
```json
{ "email": "mona@example.com", "password": "Test@12345" }
```

**Login response**
```json
{
  "token": "eyJhbGciOi...",
  "expiresAt": "2026-12-08T00:38:04Z",
  "user": { "id": "...", "fullName": "Mona Ali", "email": "mona@example.com", "phoneNumber": "...", "role": "Patient" }
}
```

**Create staff user body** (Admin)
```json
{
  "fullName": "Ahmed Saeed",
  "email": "medic@example.com",
  "password": "Test@12345",
  "phoneNumber": "01011111111",
  "role": "Paramedic",
  "hospitalId": 1,
  "departmentId": null
}
```
`role` can be `Operator`, `HospitalStaff`, `Paramedic`, or `Doctor`. `hospitalId` is required for HospitalStaff and Paramedic.

---

## 2. Patients – `/api/patients`

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| GET | `/api/patients/me` | Patient | My patient profile |
| PUT | `/api/patients/me` | Patient | Update my info |
| GET | `/api/patients/{patientId}` | Admin, or the patient himself | Patient details |
| PUT | `/api/patients/{patientId}` | Admin, or the patient himself | Update patient info |

**Update body**
```json
{ "dateOfBirth": "2000-05-10", "gender": 1, "address": "Mansoura" }
```

---

## 3. Medical Profile – `/api/patients/{patientId}/...`

Reading: Doctor, Admin, the patient himself, and the Paramedic **only while he has an active mission** for this patient.

| Method | Endpoint | Who can edit | Description |
|--------|----------|--------------|-------------|
| GET | `/medical-profile` | – | Get medical profile |
| PUT | `/medical-profile` | Patient, Doctor, Admin | Create / update medical profile |
| GET | `/chronic-diseases` | – | List chronic diseases |
| POST | `/chronic-diseases` | Patient, Doctor, Admin | Add a chronic disease |
| PUT | `/chronic-diseases/{chronicDiseaseId}` | Patient, Doctor, Admin | Update |
| DELETE | `/chronic-diseases/{chronicDiseaseId}` | Patient, Doctor, Admin | Remove |
| GET | `/allergies` | – | List allergies |
| POST | `/allergies` | Patient, Doctor, Admin | Add an allergy |
| PUT | `/allergies/{allergyId}` | Patient, Doctor, Admin | Update |
| DELETE | `/allergies/{allergyId}` | Patient, Doctor, Admin | Remove |
| GET | `/medications` | – | List medications |
| POST | `/medications` | Patient, Doctor, Admin | Add a medication |
| PUT | `/medications/{medicationId}` | Patient, Doctor, Admin | Update |
| DELETE | `/medications/{medicationId}` | Patient, Doctor, Admin | Remove |
| GET | `/emergency-contacts` | – | List emergency contacts |
| POST | `/emergency-contacts` | Patient, Admin | Add a contact |
| PUT | `/emergency-contacts/{contactId}` | Patient, Admin | Update |
| PUT | `/emergency-contacts/{contactId}/primary` | Patient, Admin | Make it the primary contact |
| DELETE | `/emergency-contacts/{contactId}` | Patient, Admin | Delete |

**Examples**
```json
// PUT /medical-profile
{ "bloodType": "A+", "primaryConditions": "Asthma", "currentNotes": "Uses inhaler" }

// POST /chronic-diseases
{ "name": "Asthma", "description": "", "diagnosedAt": "2015-01-01", "notes": "" }

// POST /allergies
{ "name": "Penicillin", "severity": "High", "reaction": "Rash" }

// POST /medications
{ "name": "Salbutamol", "dosage": "100 mcg", "frequency": "When needed", "startDate": "2024-01-01" }

// POST /emergency-contacts
{ "fullName": "Ali Hassan", "relationship": "Brother", "phoneNumber": "01022222222", "isPrimary": true }
```

---

## 4. Emergency Requests – `/api/emergency-requests`

### Requests

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| POST | `/api/emergency-requests` | Patient | Create a new emergency request |
| GET | `/api/emergency-requests/mine` | Patient | My requests |
| GET | `/api/emergency-requests` | Operator, Admin | Search all requests (filter + paging) |
| GET | `/api/emergency-requests/{requestId}` | Patient (own), Staff | Request details |
| GET | `/api/emergency-requests/by-patient/{patientId}` | Operator, Admin | Requests of one patient |
| POST | `/api/emergency-requests/{requestId}/cancel` | Patient | Cancel my request |
| POST | `/api/emergency-requests/{requestId}/status` | Operator, Paramedic, Admin | Change the status |
| GET | `/api/emergency-requests/{requestId}/status-history` | Patient (own), Staff | Status timeline |

**Create body**
```json
{
  "emergencyTypeId": 1,
  "description": "Severe asthma attack",
  "latitude": 31.045,
  "longitude": 31.365,
  "addressText": "Mansoura, El Gomhoria St."
}
```

**Search query params**: `status`, `priority`, `fromDate`, `toDate`, `pageNumber`, `pageSize`
Example: `GET /api/emergency-requests?status=Submitted&pageNumber=1&pageSize=10`

**Change status body**
```json
{ "newStatus": "Confirmed" }
```

### AI Triage (Gemini)

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| POST | `/{requestId}/ai-triage` | Operator, Doctor, Admin | Get an AI suggestion for priority |
| POST | `/{requestId}/ai-triage/{aiTriageResultId}/approve` | Operator, Admin | Approve and apply the suggestion |

The AI result is only a suggestion. Nothing changes until a human approves it.

### Hospital assignments

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| POST | `/{requestId}/hospital-assignments` | Operator, Admin | Send the request to a specific hospital |
| GET | `/{requestId}/next-hospital` | Operator, Admin | Suggest the next hospital to try |
| POST | `/{requestId}/hospital-assignments/next` | Operator, Admin | Send to the next suitable hospital |
| GET | `/{requestId}/hospital-assignments` | Patient (own), Staff | Hospitals this request was sent to |
| GET | `/hospital-assignments/mine` | HospitalStaff | Requests sent to my hospital |
| POST | `/hospital-assignments/{assignmentId}/respond` | HospitalStaff, Admin | Accept or reject |
| POST | `/hospital-assignments/{assignmentId}/cancel` | Operator, Admin | Cancel a hospital assignment |

```json
// POST /{requestId}/hospital-assignments
{ "hospitalId": 1 }

// POST /hospital-assignments/{assignmentId}/respond
{ "accept": true, "notes": "We have a free bed" }
```

### Ambulance assignments

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| POST | `/{requestId}/ambulance-assignments` | HospitalStaff, Admin | Assign an ambulance + paramedic |
| GET | `/{requestId}/ambulance-assignments` | Patient (own), Staff | Ambulance assignments of a request |
| GET | `/ambulance-assignments/{assignmentId}` | Staff | One assignment |
| GET | `/ambulance-assignments/mine` | Paramedic | My missions |

```json
// POST /{requestId}/ambulance-assignments
{ "ambulanceId": 1, "paramedicId": 1 }
```

---

## 5. Hospitals – `/api/hospitals`

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| GET | `/api/hospitals?activeOnly=true` | Logged in | List hospitals |
| GET | `/api/hospitals/{hospitalId}` | Logged in | Hospital details |
| POST | `/api/hospitals` | Operator, Admin | Add a hospital |
| PUT | `/api/hospitals/{hospitalId}` | Operator, Admin | Update a hospital |
| PATCH | `/api/hospitals/{hospitalId}/active` | Operator, Admin | Activate / deactivate |
| GET | `/api/hospitals/{hospitalId}/departments?activeOnly=true` | Staff | Departments |
| GET | `/api/hospitals/{hospitalId}/beds?departmentId=&availableOnly=` | Staff | Beds |
| GET | `/api/hospitals/{hospitalId}/paramedics?availableOnly=true` | HospitalStaff, Admin | Paramedics of the hospital |

```json
// POST /api/hospitals
{
  "name": "Mansoura University Hospital",
  "address": "El Gomhoria St.",
  "latitude": 31.04,
  "longitude": 31.36,
  "phoneNumber": "0502200000"
}
```

---

## 6. Ambulances – `/api/ambulances`

All need a Staff role.

| Method | Endpoint | Roles | Description |
|--------|----------|-------|-------------|
| GET | `/api/ambulances?hospitalId=1&availableOnly=false` | Staff | Ambulances of a hospital |
| GET | `/api/ambulances/{ambulanceId}` | Staff | One ambulance |
| POST | `/api/ambulances` | HospitalStaff, Admin | Add an ambulance |
| PUT | `/api/ambulances/{ambulanceId}` | HospitalStaff, Admin | Update vehicle number |
| PUT | `/api/ambulances/{ambulanceId}/status` | Operator, HospitalStaff, Admin | Change status |
| PATCH | `/api/ambulances/{ambulanceId}/active` | Operator, HospitalStaff, Admin | Activate / deactivate |
| PUT | `/api/ambulances/{ambulanceId}/location` | Paramedic, Admin | Send live location |

```json
// POST /api/ambulances
{ "hospitalId": 1, "vehicleNumber": "AMB-101" }

// PUT /{ambulanceId}/status
{ "status": "Available" }

// PATCH /{ambulanceId}/active
{ "isActive": false }

// PUT /{ambulanceId}/location
{ "latitude": 31.05, "longitude": 31.37 }
```

---

## 7. Real-time (SignalR)

Hub URL: `/hubs/emergency`. Send the JWT token in the query string: `/hubs/emergency?access_token=<token>`.

Methods the client can call:

| Method | Description |
|--------|-------------|
| `JoinRequest(requestId)` | Follow one request |
| `LeaveRequest(requestId)` | Stop following |
| `JoinHospital(hospitalId)` | Get updates of a hospital |

Events the server sends:

| Event | When |
|-------|------|
| `RequestStatusChanged` | A request status changed |
| `HospitalAssignmentChanged` | A hospital got / answered a request |
| `AmbulanceChanged` | Ambulance status or location changed |
| `Notification` | General notification `{ title, message }` |

---

## 8. Enums

| Enum | Values |
|------|--------|
| RequestStatus | Submitted, Confirmed, SentToHospital, AmbulanceAssigned, OnTheWay, Arrived, PickedUp, GoingToHospital, AtHospital, Completed, Cancelled, Invalid |
| Priority | Low, Medium, High, Critical |
| AssignmentStatus | Pending, Accepted, Rejected, Cancelled |
| AmbulanceStatus | Available, Busy, Offline |
| Gender | Male, Female |

**Note:** responses return enums as numbers (starting from 0), e.g. `"currentStatus": 4` means `OnTheWay`, and `gender` in register / update must be sent as a number (`0` = Male, `1` = Female). Status fields in request bodies (`newStatus`, ambulance `status`) accept the name as text.

### Request flow

```
Submitted → Confirmed → SentToHospital → AmbulanceAssigned → OnTheWay
→ Arrived → PickedUp → GoingToHospital → AtHospital → Completed
```
The paramedic can only move the status one step forward. A request can also become `Cancelled` or `Invalid`.
