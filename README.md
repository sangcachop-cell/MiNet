# MiNet - Social Networking Platform

MiNet is a modern developer social networking platform built with **ASP.NET Core MVC + REST API (.NET 10 LTS)**, **SignalR**, **WebRTC**, and **Flutter (`MiNet.Mobile`)**. It features real-time notifications, chat, 1-on-1 calls, GitHub Explore, code-block posts, stories, and social connectivity.

## 🚀 Features

- **Social Interaction**: Create posts with hashtags, follow friends, and share stories.
- **Real-time Notifications**: Instant updates using **SignalR**.
- **Authentication**: Secure login with **ASP.NET Core Identity**, plus **Google** and **GitHub** OAuth integration.
- **Admin Dashboard**: Comprehensive management tools for users and content.
- **Responsive Design**: Modern UI designed for a seamless user experience.

## 🛠️ Tech Stack

- **Backend**: .NET 10 LTS (C#)
- **Database**: Oracle Database 23ai / 26ai Free (EF Core 10 — `Oracle.EntityFrameworkCore`)
- **Web Frontend**: Razor Views, Tailwind CSS, JavaScript (SignalR + WebRTC)
- **Mobile Client**: Flutter (`MiNet.Mobile`)
- **Auth**: ASP.NET Core Identity, JWT Bearer + Refresh Token Rotation, OAuth 2.0 (Google, GitHub)

## ⚡ Quick Start (Out-of-the-box)

If you have **Visual Studio** or the **.NET 10 SDK** installed with **Oracle AI Database 26ai Free** (or Oracle 23ai Free), you can run MiNet immediately:

1. **Clone the repository**:
   ```bash
   git clone https://github.com/tuantran2409/MiNet.git
   cd MiNet
   ```
2. **Provision Oracle Schema**:
   Edit placeholders in `scripts/oracle-setup.sql` and run as `SYS`:
   ```bash
   sqlplus sys/<SYS_PASSWORD>@localhost:1521/FREEPDB1 as sysdba @scripts/oracle-setup.sql
   ```
3. **Configure Connection String (local secret, never commit passwords)**:
   ```bash
   dotnet user-secrets --project MiNet set "ConnectionStrings:DefaultConnection" "User Id=MINET;Password=<MINET_PASSWORD>;Data Source=localhost:1521/FREEPDB1"
   ```
4. **Run the Project**:
   ```bash
   dotnet run --project MiNet
   ```
   *All Oracle tables and seed data will be automatically created via EF Core migrations (`MiNet.Data/OracleMigrations`) on the first run.*

## ⚙️ Detailed Setup Instructions

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Oracle AI Database 26ai Free](https://www.oracle.com/database/free/get-started/) (or Oracle 23ai Free, listening on `localhost:1521/FREEPDB1`)
- [Visual Studio 2022](https://visualstudio.microsoft.com/vs/) (or VS Code / JetBrains Rider)

### Installation

1. **Clone the repository**:
   ```bash
   git clone https://github.com/tuantran2409/MiNet.git
   cd MiNet
   ```

2. **Configure the Database**:
   Use `MiNet/appsettings.Development.json` (gitignored) or `dotnet user-secrets` to set `ConnectionStrings:DefaultConnection` (do not commit real passwords to tracked `appsettings.json`):
   ```json
   "ConnectionStrings": {
     "DefaultConnection": "User Id=MINET;Password=<MINET_PASSWORD>;Data Source=localhost:1521/FREEPDB1"
   }
   ```
   To run integration tests (`MiNet.Tests`), set user environment variable `MINET_TEST_ORACLE_ADMIN`:
   ```bash
   setx MINET_TEST_ORACLE_ADMIN "User Id=MINET_TEST_ADMIN;Password=<TEST_ADMIN_PASSWORD>;Data Source=localhost:1521/FREEPDB1"
   ```

3. **Configure Secrets & OAuth (Optional)**:
   Store `Jwt:Key` and optional **Google** / **GitHub** `ClientId` & `ClientSecret` via `dotnet user-secrets` (never commit real secrets to `appsettings.json`).

4. **Run the Application**:
   The database will be automatically created and seeded on the first run.
   ```bash
   dotnet run --project MiNet
   ```
   Or open `MiNet.sln` in Visual Studio and press **F5**.

## 📂 Project Structure

- **MiNet/**: The main Web Application project (MVC).
- **MiNet.Data/**: The Data Access layer (Models, DbContext, Services).

### 🔑 Default Credentials

Once the application is running, you can log in with these test accounts:

| Role | Username (Email) | Password |
| :--- | :--- | :--- |
| **Admin** | `admin@gmail.com` | `Coding@1234?` |
| **User** | `user@gmail.com` | `Coding@1234?` |

---
*Developed with ❤️ by [tuantran2409](https://github.com/tuantran2409)*
