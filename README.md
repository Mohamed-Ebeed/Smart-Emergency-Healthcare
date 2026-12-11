# Smart Emergency Response & Healthcare Coordination

DEPI graduation project - Full Stack .NET track.

A system for handling medical emergencies. The patient sends a request from the website with his location, the operator reviews it and sends it to a hospital, the hospital accepts and assigns an ambulance + paramedic, and the patient can follow the status until the case is completed.

## Team
- Mohamed Ahmed Mahmoud Ebeed (Team Leader)
- Omar Mohamed Hamza
- Abdelrhman Ahmed Ibrahim
- Doha Mohamed Osman
- Ahmed Ali

## Features
- Patient: register/login (also with Google), profile, medical info (diseases, allergies, medications, emergency contacts), create emergency request, follow request status
- Operator: view all requests, AI triage suggestion with Gemini (needs approval), send request to a hospital
- Hospital staff: accept/reject requests, assign ambulance and paramedic, manage ambulances
- Paramedic: see current mission, update status step by step, send live location, see patient medical info during the mission
- Doctor: see assigned cases and the department queue, save the assessment and treatment notes, mark the case complete
- Admin: create staff accounts and manage users
- Live updates using SignalR + SMS notifications using Twilio (optional)

## Technologies
- ASP.NET Core Web API (.NET 10)
- ASP.NET Core MVC + Bootstrap 5
- SQL Server + Entity Framework Core (Code First)
- ASP.NET Identity, JWT, Google login
- SignalR
- Gemini API, Twilio
- Swagger
- Clean Architecture

## Project structure
```
SmartEmergency/
  SmartEmergency.Domain          -> entities and enums
  SmartEmergency.Application     -> DTOs, interfaces, services
  SmartEmergency.Infrastructure  -> DbContext, migrations, identity
  SmartEmergency.API             -> controllers, JWT, SignalR hub
  SmartEmergency.Web             -> MVC website (calls the API)
```
## Documents
- `Project Planning & Documentation/` -> proposal, plan, task assignment, risks, KPIs, literature review
- `Requirements/` -> stakeholders, user stories, use cases, functional and non-functional requirements
- `System Analysis & Design/` -> use case diagram, architecture, ERD, database schema, class, sequence and state diagrams
- `Final Docs/` -> testing report (test plan, test cases, bug reports), user manual, technical documentation, UI/UX guidelines, extra diagrams (DFD, activity, component, deployment), presentation and infographic

## How to run
You need Visual Studio 2026, .NET 10 SDK and SQL Server.

1. Open `SmartEmergency/SmartEmergency.slnx`
2. Check the connection string in `SmartEmergency.API/appsettings.json` (if you use SQL Express make it `Server=.\\SQLEXPRESS`, but don't push this change)
3. Right click on SmartEmergency.API > Manage User Secrets and add:
```json
{
  "Jwt": { "Key": "any-long-random-key-at-least-32-chars" },
  "SeedAdmin": {
    "Email": "admin@example.com",
    "Password": "Admin@12345"
  }
}
```
4. In Package Manager Console (default project: SmartEmergency.Infrastructure) run:
```
Update-Database -StartupProject SmartEmergency.API
```
5. Run the API and the Web together (multiple startup projects)
   - API / Swagger: https://localhost:7208/swagger
   - Website: https://localhost:7179
6. Login with the admin account you added in step 3. The admin creates the staff accounts, patients register from the site.

Google login, Gemini and Twilio are optional, their setup is in `SmartEmergency/SETUP-AND-TEST.md`.

If login keeps saying "Invalid email or password" even with the right password, make sure the API is running and turn off any VPN/proxy app, it blocks the site from reaching the API.

## API
All endpoints are in [API_Documentation.md](API_Documentation.md), or open Swagger while the API is running.

Please don't push any keys or passwords, keep them in User Secrets.

