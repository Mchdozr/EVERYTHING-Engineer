FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY AlpacaTradingBot.slnx ./
COPY TradingBot.Core/TradingBot.Core.csproj TradingBot.Core/
COPY TradingBot.Worker/TradingBot.Worker.csproj TradingBot.Worker/
COPY TradingBot.Web/TradingBot.Web.csproj TradingBot.Web/
RUN dotnet restore TradingBot.Worker/TradingBot.Worker.csproj
RUN dotnet restore TradingBot.Web/TradingBot.Web.csproj
COPY . .
RUN dotnet publish TradingBot.Worker/TradingBot.Worker.csproj -c Release -o /app/worker --no-restore
RUN dotnet publish TradingBot.Web/TradingBot.Web.csproj -c Release -o /app/web --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/worker ./worker
COPY --from=build /app/web ./web
COPY docker/start.sh /app/start.sh
RUN sed -i 's/\r$//' /app/start.sh && chmod +x /app/start.sh && mkdir -p /data
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
ENV BOT_DATA_DIR=/data
ENV Bot__DatabasePath=/data/trading.db
ENV Bot__UsePaperTrading=true
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 \
  CMD curl -fsS http://127.0.0.1:8080/ || exit 1
ENTRYPOINT ["/app/start.sh"]
