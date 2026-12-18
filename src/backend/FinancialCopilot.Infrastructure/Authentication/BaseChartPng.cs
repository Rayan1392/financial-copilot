using System.Globalization;
using System.Security.Cryptography;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Telegram;
using SkiaSharp;

namespace FinancialCopilot.Infrastructure.Authentication;

public static class BaseChartPng
{
    // Only public OHLCV bars enter the renderer. No paid geometry or user-specific cache.
    public static TelegramAssistantMediaAttachment Render(BaseChartAnswer answer)
    {
        var bars = answer.Page.Bars;
        if (bars.Count is < 1 or > 90) throw new InvalidDataException("Invalid chart length.");
        using var bitmap = new SKBitmap(1200, 720);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = true, StrokeWidth = 2 };
        using var font = new SKFont(SKTypeface.Default, 20);
        canvas.Clear(SKColors.White);
        var low = bars.Min(b => b.Low);
        var high = bars.Max(b => b.High);
        var margin = Math.Max((high - low) * 0.06, Math.Abs(high) * 0.001 + 0.01);
        low -= margin;
        high += margin;
        float Y(double price) => 540 - (float)((price - low) / (high - low) * 510);
        var volume = Math.Max(1, bars.Max(b => b.Volume ?? 0));
        var step = 1040f / bars.Count;
        var width = Math.Min(18, step * 0.68f);
        var ink = SKColor.Parse("#334155");
        for (var n = 0; n <= 6; n++)
        {
            var price = low + (high - low) * n / 6;
            paint.Color = SKColor.Parse("#e2e8f0");
            canvas.DrawLine(24, Y(price), 1064, Y(price), paint);
            paint.Color = ink;
            canvas.DrawText(price.ToString("N0", CultureInfo.InvariantCulture), 1075, Y(price) + 7, SKTextAlign.Left, font, paint);
        }
        var labelStep = (int)Math.Ceiling(bars.Count / 6d);
        for (var n = 0; n < bars.Count; n++)
        {
            var b = bars[n];
            var x = 24 + step * (n + 0.5f);
            paint.Color = b.Close >= b.Open ? SKColor.Parse("#00846b") : SKColor.Parse("#c53345");
            canvas.DrawLine(x, Y(b.High), x, Y(b.Low), paint);
            canvas.DrawRect(x - width / 2, Y(Math.Max(b.Open, b.Close)), width,
                Math.Max(2, Math.Abs(Y(b.Open) - Y(b.Close))), paint);
            var height = (float)((b.Volume ?? 0) / volume * 100);
            canvas.DrawRect(x - width / 2, 655 - height, width, height, paint);
            if ((bars.Count - 1 - n) % labelStep == 0)
            {
                paint.Color = ink;
                canvas.DrawText(b.ShamsiDate, Math.Max(75, x), 694, SKTextAlign.Center, font, paint);
            }
        }
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = png.ToArray();
        return new("photo", "image/png", $"chart-{answer.Page.Instrument.InsCode}.png",
            Convert.ToBase64String(bytes), Convert.ToHexStringLower(SHA256.HashData(bytes)), "chart-215-v1");
    }
}
