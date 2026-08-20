# 📝 Task Management Backend API

A secure, production-style Task Management Backend API built with **.NET 10**, **ASP.NET Core Web API**, and a **Clean Architecture (DDD-style)** design. It ships with JWT authentication (with **refresh token rotation**), Redis caching, background processing, soft deletes, and a full unit-test suite.

> 💡 **The goal of this project is simple:** a real-world task tracker backend you can run locally, click through in Swagger, and verify every business rule end-to-end.

---

## ✨ Features at a Glance

| Area                | What you get |
|---------------------|--------------|
| 🔐 Authentication   | Register / Login / Profile with JWT |
| 🔄 Refresh Tokens   | Rotated (single-use), hashed at rest, revocable |
| 👥 User Management  | Admin-only list / create / delete (with **soft delete**) |
| ✅ Task Management  | Create / list / get / update status — **private per user** |
| 🧠 Business Rules   | Duplicate-title guard, priority sorting, admin-protection |
| 🚀 Performance      | Redis cache for `GetTaskById` with auto-invalidation |
| ⚙️ Background Jobs  | `BackgroundService` worker consuming a task queue |
| 🧪 Testing          | 26 xUnit unit tests covering all business rules |

---

## 🏗️ Architecture (Clean Architecture / DDD)

```text
┌─────────────────────────────────────────────────────────────┐
│                        TaskManager.API                      │
│   Controllers · Exception Middleware · Swagger (JWT) · DI   │
└───────────────┬──────────────────────┬──────────────────────┘
                │ depends on           │ depends on
        ┌───────▼────────┐    ┌────────▼──────────┐
        │  Application   │    │  Infrastructure   │
        │  Services/DTOs │◄───│  EF Core · Redis   │
        │  Business Rules│    │  Background Worker │
        │  Exceptions    │    │  Repositories/UoW  │
        └───────┬────────┘    └────────┬──────────┘
                │ depends on           │ depends on
        ┌───────▼──────────────────────▼──────────┐
        │              TaskManager.Domain         │
        │   Entities · Enums · Interfaces         │
        └─────────────────────────────────────────┘
```

**Rule of thumb:** dependencies point *inward*. The Domain knows nothing about EF, Redis, or HTTP. (Infrastructure references Application only to implement the `ITaskQueue` contract — a pragmatic, documented trade-off.)

---

## 🧰 Tech Stack

| Concern          | Technology |
|------------------|------------|
| Framework        | .NET 10 / ASP.NET Core Web API |
| Database         | SQL Server / LocalDB + EF Core (`EnsureCreated`) |
| Auth             | JWT Bearer + Refresh Tokens (SHA-256 hashed) |
| Passwords        | BCrypt |
| Caching          | Redis (`StackExchange.Redis`) |
| Background jobs  | `BackgroundService` + in-memory queue |
| API Docs         | Swagger / Swashbuckle (with Authorize button) |
| Tests            | xUnit + Moq |

---

## 🚀 Setup & Run

### 1. Prerequisites
- .NET 10 SDK
- SQL Server (LocalDB from Visual Studio is enough) or full SQL Server
- Redis running on `localhost:6379`

### 2. Start Redis (Windows, no installer)
```powershell
# Download Redis portable from https://github.com/tporadowski/redis/releases
# Extract, then run:
redis-server.exe --port 6379 --maxmemory 256mb
```

### 3. Configure & Run
Connection string + JWT settings live in `TaskManager.API/appsettings.json` (LocalDB is preconfigured).

```bash
dotnet run --project TaskManager.API
```

On first run the database is created automatically (`EnsureCreated`) and the **default admin is seeded**.

### 4. Open Swagger
```
http://localhost:5050/swagger/index.html
```

### 5. Run the tests
```bash
dotnet test
```

---

## 🔑 Seeded Admin

| Field    | Value             |
|----------|-------------------|
| Email    | `admin@example.com` |
| Password | `Admin@123`       |

---

## 📚 API Reference

| Method | Endpoint                  | Access        | Description |
|--------|---------------------------|---------------|-------------|
| POST   | `/api/Auth/register`      | Public        | Create account → returns JWT + refresh token |
| POST   | `/api/Auth/login`         | Public        | Login → returns JWT + refresh token |
| POST   | `/api/Auth/refresh`       | Public        | Exchange a refresh token for a new token pair |
| POST   | `/api/Auth/logout`        | Public        | Revoke a refresh token |
| GET    | `/api/Auth/me`            | Authenticated | Current user profile |
| GET    | `/api/Admin/users`        | Admin         | List all users |
| POST   | `/api/Admin/users`        | Admin         | Create a user |
| DELETE | `/api/Admin/users/{id}`   | Admin         | Soft-delete a user (admins protected) |
| POST   | `/api/Tasks`              | Authenticated | Create a task (enqueued to background worker) |
| GET    | `/api/Tasks`              | Authenticated | List **own** tasks (priority-sorted) |
| GET    | `/api/Tasks/{id}`         | Authenticated | Get own task (Redis-cached) |
| PUT    | `/api/Tasks/{id}/status`  | Authenticated | Update own task status (invalidates cache) |

**Enum reference:**
- `Priority: 1 = Low, 2 = Medium, 3 = High`
- `Status: 1 = Pending, 2 = InProgress, 3 = Done`

---

## 🧪 End-to-End Testing Guide (Do this in Swagger, in order)

### Phase A — Authentication

**A1. Register a new user**
```json
{ "email": "demo@example.com", "password": "Demo@123", "name": "Demo User" }
```
✅ Expect: `200` + `token` + `refreshToken` + `"role": "User"`

**A2. Duplicate email (negative case)**
Re-send the same body → `400` `"Email is already registered."`

**A3. Login**
```json
{ "email": "demo@example.com", "password": "Demo@123" }
```
✅ Expect: `200` + fresh token pair

**A4. Wrong password (negative case)**
```json
{ "email": "demo@example.com", "password": "wrong" }
```
✅ Expect: `400` `"Invalid email or password."`

**A5. Authorize (attach the token)**
Click **Authorize** → paste the `token` (no "Bearer" prefix) → Authorize. Every request now carries it automatically.

**A6. Get my profile**
`GET /api/Auth/me` → `200` with your `id`, `name`, `email`, `role`.

### Phase B — Tasks (Business Rules)

**B1. Create three tasks with different priorities**
```json
{ "title": "Prepare the demo",  "priority": 3 }
{ "title": "Review the README", "priority": 1 }
{ "title": "Push to GitHub",    "priority": 2 }
```

**B2. List tasks — check sorting (rule: High → Medium → Low)**
`GET /api/Tasks` → order must be: *Prepare the demo* → *Push to GitHub* → *Review the README*.

**B3. Duplicate title same day (negative case)**
Re-create `"Prepare the demo"` → `400` `"A task with the same title has already been created today."`

**B4. Get by id + Redis cache**
`GET /api/Tasks/1` → then check the cache key:
```powershell
redis-cli.exe -p 6379 keys "TaskManager_*"
# => TaskManager_task_1_user_2
```

**B5. Update status + cache invalidation**
`PUT /api/Tasks/1/status` with `{ "status": 2 }` → status becomes `InProgress` → re-check Redis → **key is gone** (invalidated automatically).

**B6. Ownership isolation (negative case)**
Create a second account, log in, and request `GET /api/Tasks/1` → `404` `"Task not found or access denied."`

### Phase C — Security & Roles

**C1. No token (negative case)** — log out of Authorize → `GET /api/Tasks` → `401`.

**C2. Non-admin hits admin endpoint (negative case)** — with a normal user token → `GET /api/Admin/users` → `403`.

**C3. Admin access** — login as `admin@example.com / Admin@123` → **Authorize** → `GET /api/Admin/users` → `200` with the user list.

### Phase D — Admin Domain

**D1. Create a user** → `POST /api/Admin/users`
```json
{ "name": "Temp User", "email": "temp@example.com", "password": "Temp@123" }
```

**D2. Soft-delete that user** → `DELETE /api/Admin/users/{id}` → `"User deleted successfully."`

**D3. Prove it is a soft delete** — check the database row still exists:
```sql
SELECT Id, Email, IsDeleted FROM Users;
-- deleted row IsDeleted = 1
```
🎥 *Bonus shot: `UPDATE Users SET IsDeleted = 0 WHERE Email = 'temp@example.com'` and the user can log in again.*

**D4. Admin self-delete is blocked (negative case)** → `DELETE /api/Admin/users/1` → `400` `"Cannot delete an admin user."`

### Phase E — Refresh Tokens

**E1. Get a refresh token** — from **A1/A3** save the `refreshToken`.

**E2. Rotate it** → `POST /api/Auth/refresh`
```json
{ "refreshToken": "<your refresh token>" }
```
✅ Expect: a brand-new token pair.

**E3. Reuse the old one (negative case)** → `400` `"Invalid or expired refresh token."` (single-use rotation).

**E4. See the audit trail in the DB:**
```sql
SELECT Id, LEFT(TokenHash,10) AS Hash, IsUsed, IsRevoked FROM RefreshTokens;
```
→ old rows show `IsUsed = 1`; stored values are hashes, never plaintext.

**E5. Logout** → `POST /api/Auth/logout` with your current refresh token → `"Logged out successfully."` → trying to refresh with it returns `400`.

### Phase F — Background Worker
Watch the API console while creating tasks (B1) — you'll see the worker log lines like:
```
Task queued  → Task processed: "Prepare the demo"
```
This proves the `BackgroundService` is consuming the queue in real time.

### Phase G — Global Error Handling
Hunt for a non-existent resource, e.g. `GET /api/Tasks/9999` with a valid token → structured error body with `statusCode` + `traceId` (not a raw exception dump).

---

## 🎬 Video Walkthrough — Recording Outline

A short walkthrough video accompanies this project. There is one recording segment per requirement, in order:

| # | Topic | What to show |
|---|-------|--------------|
| 1 | 🧱 **Project structure** | The solution window: `Domain / Application / Infrastructure / API / Tests` and one line about each |
| 2 | 🏗️ **Architecture approach** | The dependency diagram above — why the Domain stays pure, why `Infrastructure` implements the contracts |
| 3 | 🔐 **Authentication & authorization flow** | Register → Login → Authorize in Swagger → `/me`; then `401` without token and `403` on admin endpoints |
| 4 | 👑 **Seeded admin** | `GET /api/Admin/users` with `admin@example.com / Admin@123` — show the seeded admin row |
| 5 | 👤 **User & Admin APIs** | Register/Login/Profile for users; admin list/create/delete + the admin self-delete `400` |
| 6 | ✅ **Task APIs** | Create 3 tasks (High/Medium/Low) → list shows priority sorting → duplicate title `400` → status update |
| 7 | 🚀 **Redis usage** | `GET /api/Tasks/1` → `redis-cli keys "TaskManager_*"` shows the key → update status → key is gone |
| 8 | ⚙️ **Background processing** | The API console logs `Task queued → Task processed` while creating tasks |
| 9 | 🧠 **Business logic** | Duplicate-title guard, priority sorting, admin self-delete guard, soft delete + login block — each with its expected `4xx` |

**Suggested recording style:** 8–10 minutes, Swagger UI + the solution explorer, narrated with the checklist above. The exact requests and expected responses for every segment live in the *Testing Guide* sections above.

---

## 🧪 Unit Tests (26 tests)

```bash
dotnet test
```

```
Passed! - Failed: 0, Passed: 26, Total: 26
```

| Suite | Coverage |
|-------|----------|
| `AuthServiceTests` (6)     | register/login/profile, password hashing, duplicate email, wrong password |
| `TaskServiceTests` (10)    | duplicate-title rule, sorting, cache hit/miss, ownership, status+invalidation |
| `AdminServiceTests` (6)    | user list, create, duplicate email, admin-delete protection, soft delete |
| `RefreshTokenTests` (4)    | rotation, expiry rejection, reuse rejection, logout revocation |

---

## 🔎 Project Structure

```
TaskManagerAPI/
├─ TaskManager.Domain/          Entities, Enums, Repository/UoW interfaces
├─ TaskManager.Application/     DTOs, Services, Business rules, Exceptions
├─ TaskManager.Infrastructure/  EF Core, Repositories, Redis cache, Background worker, Seeding
├─ TaskManager.API/             Controllers, Middleware, Swagger, DI wiring
├─ TaskManager.Tests/           xUnit + Moq unit tests
└─ README.md
```

**Key files:**
- `TaskManager.API/Extensions/ServiceCollectionExtensions.cs` — DI wiring (DB, JWT, Redis, Swagger)
- `TaskManager.API/Middlewares/ExceptionMiddleware.cs` — global error handling
- `TaskManager.Application/Services/TaskService.cs` — task rules + Redis + queue
- `TaskManager.Application/Services/AuthService.cs` — JWT + refresh token rotation
- `TaskManager.Infrastructure/Data/DatabaseSeeder.cs` — admin seeding

---

## 📌 Assumptions & Decisions

- DB is created with `EnsureCreated()` (no EF migrations) to keep the demo lightweight.
- Redis is required; endpoints that hit the cache fail fast if Redis is down (by design).
- Foreign tasks are treated as `404` (not `403`) to avoid leaking whether a task exists.
- Refresh tokens are stored hashed and rotated on every use; logout revokes them.
- Deleted users are hidden by an EF global query filter; the admin cannot delete other admins.

---

## 🛠️ Troubleshooting

| Problem | Fix |
|---------|-----|
| `Redis connection refused` | Start `redis-server` on port 6379 |
| Port 5050 already in use | `netstat -ano \| findstr :5050` then stop the PID, or change `applicationUrl` |
| Database schema mismatch after code changes | Stop the API, drop `TaskManagerDb`, restart (schema is recreated) |
| Swagger shows no Authorize button | Swagger runs with the JWT bearer scheme — check the API started in Development |