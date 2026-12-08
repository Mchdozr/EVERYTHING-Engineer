namespace TradingBot.Core.Indicators;

public static class TechnicalIndicators
{
    public static decimal? Sma(IReadOnlyList<decimal> values, int period)
    {
        if (values.Count < period || period <= 0)
        {
            return null;
        }

        decimal sum = 0m;
        for (var i = values.Count - period; i < values.Count; i++)
        {
            sum += values[i];
        }

        return sum / period;
    }

    public static decimal? Rsi(IReadOnlyList<decimal> closes, int period)
    {
        if (closes.Count <= period || period <= 0)
        {
            return null;
        }

        decimal gain = 0m;
        decimal loss = 0m;
        var start = closes.Count - period;

        for (var i = start; i < closes.Count; i++)
        {
            var change = closes[i] - closes[i - 1];
            if (change >= 0)
            {
                gain += change;
            }
            else
            {
                loss -= change;
            }
        }

        if (loss == 0m)
        {
            return 100m;
        }

        var rs = (gain / period) / (loss / period);
        return 100m - (100m / (1m + rs));
    }

    public static decimal? Atr(IReadOnlyList<Models.BarData> bars, int period)
    {
        if (bars.Count <= period || period <= 0)
        {
            return null;
        }

        decimal sum = 0m;
        for (var i = bars.Count - period; i < bars.Count; i++)
        {
            sum += TrueRange(bars[i], bars[i - 1].Close);
        }

        return sum / period;
    }

    public static (decimal Upper, decimal Lower, decimal Mid)? Donchian(
        IReadOnlyList<Models.BarData> bars,
        int period,
        int endIndexExclusive)
    {
        if (period <= 0 || endIndexExclusive < period || endIndexExclusive > bars.Count)
        {
            return null;
        }

        var start = endIndexExclusive - period;
        decimal upper = decimal.MinValue;
        decimal lower = decimal.MaxValue;
        for (var i = start; i < endIndexExclusive; i++)
        {
            upper = Math.Max(upper, bars[i].High);
            lower = Math.Min(lower, bars[i].Low);
        }

        return (upper, lower, (upper + lower) / 2m);
    }

    public static decimal? Adx(IReadOnlyList<Models.BarData> bars, int period)
    {
        if (period <= 0 || bars.Count < period * 2 + 1)
        {
            return null;
        }

        var plusDm = new List<decimal>();
        var minusDm = new List<decimal>();
        var tr = new List<decimal>();

        for (var i = 1; i < bars.Count; i++)
        {
            var up = bars[i].High - bars[i - 1].High;
            var down = bars[i - 1].Low - bars[i].Low;
            plusDm.Add(up > down && up > 0 ? up : 0m);
            minusDm.Add(down > up && down > 0 ? down : 0m);
            tr.Add(TrueRange(bars[i], bars[i - 1].Close));
        }

        if (tr.Count < period)
        {
            return null;
        }

        decimal atr = tr.Take(period).Sum() / period;
        decimal smoothPlus = plusDm.Take(period).Sum() / period;
        decimal smoothMinus = minusDm.Take(period).Sum() / period;
        var dxList = new List<decimal>();

        for (var i = period; i < tr.Count; i++)
        {
            atr = ((atr * (period - 1)) + tr[i]) / period;
            smoothPlus = ((smoothPlus * (period - 1)) + plusDm[i]) / period;
            smoothMinus = ((smoothMinus * (period - 1)) + minusDm[i]) / period;
            var plusDi = atr == 0 ? 0 : 100m * smoothPlus / atr;
            var minusDi = atr == 0 ? 0 : 100m * smoothMinus / atr;
            var sum = plusDi + minusDi;
            var dx = sum == 0 ? 0 : 100m * Math.Abs(plusDi - minusDi) / sum;
            dxList.Add(dx);
        }

        if (dxList.Count < period)
        {
            return null;
        }

        decimal adx = dxList.Take(period).Sum() / period;
        for (var i = period; i < dxList.Count; i++)
        {
            adx = ((adx * (period - 1)) + dxList[i]) / period;
        }

        return adx;
    }

    public static decimal? AverageVolume(IReadOnlyList<Models.BarData> bars, int period)
    {
        if (bars.Count < period || period <= 0)
        {
            return null;
        }

        decimal sum = 0m;
        for (var i = bars.Count - period; i < bars.Count; i++)
        {
            sum += bars[i].Volume;
        }

        return sum / period;
    }

    private static decimal TrueRange(Models.BarData current, decimal previousClose) =>
        Math.Max(
            current.High - current.Low,
            Math.Max(Math.Abs(current.High - previousClose), Math.Abs(current.Low - previousClose)));
}
