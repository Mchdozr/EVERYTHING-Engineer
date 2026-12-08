FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Proje dosyalarını kopyala ve restore et
COPY EstokDemo.API/EstokDemo.API.csproj EstokDemo.API/
COPY EstokDemo.Application/EstokDemo.Application.csproj EstokDemo.Application/
COPY EstokDemo.Core/EstokDemo.Core.csproj EstokDemo.Core/
COPY EstokDemo.Infrastructure/EstokDemo.Infrastructure.csproj EstokDemo.Infrastructure/
COPY EstokDemo.Shared/EstokDemo.Shared.csproj EstokDemo.Shared/

RUN dotnet restore EstokDemo.API/EstokDemo.API.csproj

# Tüm solution içeriğini kopyala ve publish et
COPY . .
WORKDIR /src/EstokDemo.API
RUN dotnet publish -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
USER root
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
# Non-root user (aspnet base image'da pre-defined): container compromise riskini azaltır
USER app
ENTRYPOINT ["dotnet", "EstokDemo.API.dll"]


