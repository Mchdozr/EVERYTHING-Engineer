FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8081
ENV ASPNETCORE_URLS=http://+:8081
ENV ApiSettings__BaseUrl=http://api:8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Proje dosyalarını kopyala ve restore et
COPY EstokDemo.Blazor/EstokDemo.Blazor.csproj EstokDemo.Blazor/
COPY EstokDemo.Application/EstokDemo.Application.csproj EstokDemo.Application/
COPY EstokDemo.Core/EstokDemo.Core.csproj EstokDemo.Core/
COPY EstokDemo.Shared/EstokDemo.Shared.csproj EstokDemo.Shared/

RUN dotnet restore EstokDemo.Blazor/EstokDemo.Blazor.csproj

# Tüm solution içeriğini kopyala ve publish et
COPY . .
WORKDIR /src/EstokDemo.Blazor
RUN dotnet publish -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
USER root
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /home/app/.aspnet/DataProtection-Keys /home/app/.aspnet/glastok-sessions \
    && chmod 700 /home/app/.aspnet/glastok-sessions \
    && chown -R app:app /home/app/.aspnet

# Non-root user (aspnet base image'da pre-defined): container compromise riskini azaltır
USER app
ENTRYPOINT ["dotnet", "EstokDemo.Blazor.dll"]


