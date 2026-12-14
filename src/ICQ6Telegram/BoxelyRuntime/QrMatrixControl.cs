using System.Windows;
using System.Windows.Media;
using ICQ6Telegram.Config;

namespace ICQ6Telegram.BoxelyRuntime;

/// <summary>
/// Pure native WPF QR Code matrix renderer backed by ISO-18004 QrSvgEncoder.EncodeMatrix.
/// Renders crisp sharp pixels with proper quiet zone so phones scan instantaneously.
/// </summary>
public sealed class QrMatrixControl : FrameworkElement
{
    private bool[,]? _modules;

    public QrMatrixControl()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        Width = 152;
        Height = 152;
    }

    public void SetPayload(string payload)
    {
        _modules = string.IsNullOrWhiteSpace(payload) ? null : QrSvgEncoder.EncodeMatrix(payload);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_modules is null)
            return;

        int n = _modules.GetLength(0);
        const int quiet = 4;
        double side = Math.Min(ActualWidth, ActualHeight);
        double cell = Math.Floor(side / (n + quiet * 2));
        if (cell < 1) cell = side / (n + quiet * 2);

        double total = cell * (n + quiet * 2);
        double ox = Math.Floor((ActualWidth - total) / 2.0) + quiet * cell;
        double oy = Math.Floor((ActualHeight - total) / 2.0) + quiet * cell;

        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                if (_modules[r, c])
                {
                    dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, new Rect(ox + c * cell, oy + r * cell, cell, cell));
                }
            }
        }
    }
}
