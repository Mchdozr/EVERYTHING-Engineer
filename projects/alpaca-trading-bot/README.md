# Alpaca Trading Bot – Self-Improving Trading Bot

.NET trading bot for the Alpaca API with backtesting and automatic parameter tuning.

**Features**
- Strategies: Donchian breakout and SMA/RSI (`TradingBot.Core/Strategy`)
- Risk management: ATR-based stop loss / take profit, risk per trade, max open positions, cooldowns, max consecutive losses
- Backtest engine and performance metrics (profit factor etc.)
- **Self-improvement engine:** builds candidate parameter sets, backtests each one and keeps the set with the best profit factor
- Worker service for live/paper trading, web dashboard, unit tests (`TradingBot.Tests`)
- Docker + Railway deployment

**Stack:** C#, .NET, Worker Service, Blazor, xUnit, Docker, Railway
