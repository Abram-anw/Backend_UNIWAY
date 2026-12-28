# UNIWAY Backend

ASP.NET Core Web API for **UNIWAY**, a university services platform. One shared backend serves two clients:

- **Flutter mobile app** — students and prospective students
- **Web dashboard** — university staff and administrators

Both clients use the same SQL Server database.

---

## Architecture

Clean Architecture with four projects. Dependencies point inward toward `Domain`:

```mermaid
flowchart TD
    WebApi[UniWay.WebApi\nHTTP entry point] --> Application[UniWay.Application\nuse cases, DTOs, interfaces]
    WebApi --> Infrastructure[UniWay.Infrastructure\nEF Core, SQL Server, JWT, files, notifications]
    Application --> Domain[UniWay.Domain\nentities, enums, business rules]
    Infrastructure --> Application
    Infrastructure --> Domain
