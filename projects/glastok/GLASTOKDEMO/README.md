# EstokDemo - Inventory Management System

[![.NET CI](https://github.com/Mchdozr/GlastokDemo/actions/workflows/dotnet-ci.yml/badge.svg?branch=main)](https://github.com/Mchdozr/GlastokDemo/actions/workflows/dotnet-ci.yml)

## Overview
EstokDemo is a full-stack inventory management system built with:
- **Backend**: ASP.NET Core 10 Web API
- **Frontend**: Blazor Server
- **Database**: SQL Server
- **Architecture**: Clean Architecture (Domain-Driven Design)

## Project Structure
```
EstokDemo/
├── EstokDemo.API/          # Web API layer (controllers, middleware)
├── EstokDemo.Application/  # Application services, DTOs, validators
├── EstokDemo.Core/         # Domain entities, interfaces, value objects
├── EstokDemo.Infrastructure/ # Data access, repositories, EF Core
├── EstokDemo.Blazor/       # Blazor Server frontend
└── EstokDemo.Shared/       # Shared services (API client)
```

## Quick Start

### Docker (Recommended)
```bash
# Start all services
docker-compose up -d

# View logs
docker-compose logs -f

# Stop services
docker-compose down
```

### Local Development
1. **Prerequisites**
   - .NET 10 SDK
   - SQL Server (local or Docker)
   - Node.js (for frontend tooling)

2. **Configure Database**
   - Update connection string in `EstokDemo.API/appsettings.json`

3. **Run API**
   ```bash
   cd EstokDemo.API
   dotnet run
   ```

4. **Run Blazor Frontend**
   ```bash
   cd EstokDemo.Blazor
   dotnet run
   ```

## Configuration

### Environment Variables
See `.env.example` for required environment variables:
- `SA_PASSWORD` - SQL Server password
- `JWT_SECRET_KEY` - JWT signing key (min 32 characters)
- `ADMIN_PASSWORD` - Initial admin user password

### App Settings
- `appsettings.json` - Base configuration
- `appsettings.Development.json` - Development overrides
- `appsettings.Production.json` - Production overrides

## Features
- Product management with barcode support
- Category and warehouse management
- Stock movement tracking (in/out/transfer)
- Low stock alerts and reporting
- Advanced analytics and sales trends
- Web scraping for product import

## API Documentation
When running in Development mode, Swagger UI is available at:
- `http://localhost:5015/swagger`

## License
Proprietary - All rights reserved
