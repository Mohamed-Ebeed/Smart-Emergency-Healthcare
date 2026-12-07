# Local configuration and integration setup

This file explains the external credentials required by the Smart Emergency solution. **Never commit API keys, OAuth secrets, Twilio tokens, or real administrator passwords.** Keep them in Visual Studio User Secrets or environment variables.

## 1. Run the projects

Use Visual Studio's multiple startup projects and start:

- `SmartEmergency.API` — HTTPS `https://localhost:7208`
- `SmartEmergency.Web` — HTTPS `https://localhost:7179`

The API is the single development admin-seeding entry point. Run the database migrations before starting the projects.

Package Manager Console:

```powershell
Update-Database -Project SmartEmergency.Infrastructure -StartupProject SmartEmergency.API -Context ApplicationDbContext
```

## 2. First administrator

Right-click **SmartEmergency.API** in Visual Studio → **Manage User Secrets** and add:

```json
{
  "SeedAdmin": {
    "Email": "your-admin-email@example.com",
    "Password": "Use-A-Strong-Unique-Password",
    "FullName": "System Admin"
  }
}
```

The API seeds this account only in Development and only when no Admin role account exists. The password is not stored in appsettings or source control.

## 3. Gemini AI triage

Create a Gemini API key in Google AI Studio. In **SmartEmergency.API → Manage User Secrets**, add:

```json
{
  "Gemini": {
    "ApiKey": "YOUR_GEMINI_API_KEY",
    "Model": "gemini-3.8-flash"
  }
}
```

The Operator request-details page exposes **Analyze with Gemini AI**. The API sends the emergency description after basic identifier filtering and stores an advisory result in `AITriageResults`. AI output never updates the request status or priority automatically. A clinician/operator must review it.

If the key is missing or the provider is unavailable, the emergency workflow continues without AI.

## 4. Google sign-in

Create an OAuth 2.0 **Web application** client in Google Cloud Console. Add this authorized redirect URI for local development:

`https://localhost:7179/signin-google`

Right-click **SmartEmergency.Web** → **Manage User Secrets** and add:

```json
{
  "Authentication": {
    "Google": {
      "ClientId": "YOUR_GOOGLE_CLIENT_ID",
      "ClientSecret": "YOUR_GOOGLE_CLIENT_SECRET"
    }
  }
}
```

The Google button appears on the login page only when both values are configured. The callback requires a verified Google email. New Google users are created as Patients; an existing account is linked only when the verified email matches.

## 5. SMS notifications (Twilio)

Configure a Twilio account, an SMS-capable sender, and any required recipient verification/compliance for the account's trial or region. In **SmartEmergency.API → Manage User Secrets**, add:

```json
{
  "Twilio": {
    "AccountSid": "ACXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX",
    "AuthToken": "YOUR_TWILIO_AUTH_TOKEN",
    "FromNumber": "+1XXXXXXXXXX"
  }
}
```

Emergency-contact phone numbers must be stored in E.164 format (for example, `+2010XXXXXXXX`). A successful Twilio API response means the message was accepted/queued by Twilio; it is not proof that the handset received it. Without credentials, notifications remain saved in the database and SMS is not marked as submitted.

## 6. Final verification checklist

After configuring the integrations, build the solution in Visual Studio and run the following checks:

1. Patient registration, normal login, logout, and Google login.
2. Patient edits their own medical information, medications, and emergency contacts; another patient's records remain inaccessible.
3. Admin login, list users, and create Operator, HospitalStaff, Paramedic, and Doctor accounts with the required hospital/department.
4. Operator confirms a request and sends it to a suitable hospital.
5. HospitalStaff sees incoming assignments, accepts/rejects, and assigns an available ambulance and paramedic only after acceptance.
6. Paramedic sees their own missions, updates the mission lifecycle, and starts/stops location sharing.
7. Operator sees live ambulance updates, cancels an eligible hospital assignment, and cannot cancel while an ambulance assignment is active.
8. Operator runs AI triage; verify suggestions are saved and do not alter request priority/status.
9. Submit a request with an emergency contact and verify in-app notifications and (when Twilio is configured) SMS provider acceptance.
10. Complete the mission and verify the ambulance and paramedic become available again.

Do not use real patient data for the AI or SMS integration checks. Use synthetic test records and phone numbers you control.
