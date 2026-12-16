using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SkiaSharp;
using SkiaSharp.Views.Windows;

namespace SKXamlCanvasDpiRepro
{
    // Adds SKXamlCanvas rows in two ways, five times each, logs every paint and Loaded event to
    // %TEMP%\SKXamlCanvasDpiRepro.log, prints a summary and closes. Run it at a display scale above 100%.
    public sealed partial class MainWindow : Window
    {
        private const int Rounds = 5;
        private const int RowsPerRound = 8;
        // In the last round the UI thread is held this long after the late rows' Loaded, as an app's own work would,
        // which keeps their first bitmap on screen at 1 / scale of its size
        private const int HoldMilliseconds = 1500;

        private readonly string _logPath = Path.Combine(Path.GetTempPath(), "SKXamlCanvasDpiRepro.log");
        private readonly StringBuilder _log = new StringBuilder();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Dictionary<SKXamlCanvas, Row> _rows = new Dictionary<SKXamlCanvas, Row>();
        private DispatcherQueueTimer? _timer;
        private int _round;
        private bool _started;
        private bool _held;

        private sealed class Row
        {
            public string Name = "";
            public bool Late;
            public int Paints;
            public bool FirstPaintWrongScale;
            public bool LoadedSeen;
        }

        public MainWindow()
        {
            InitializeComponent();
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            AppWindow.Resize(new Windows.Graphics.SizeInt32(900, 900));
            Activated += MainWindow_Activated;
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (_started)
                return;
            _started = true;
            _timer = DispatcherQueue.CreateTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(700);
            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        private void Timer_Tick(DispatcherQueueTimer sender, object args)
        {
            if (_round == 0)
                Log("Window scale (XamlRoot.RasterizationScale): " + RootGrid.XamlRoot.RasterizationScale);
            if (_round < Rounds)
            {
                _round++;
                int round = _round;
                CompositionTarget.Rendering += AddLateRows;
                DispatcherQueue.TryEnqueue(() => AddRows(ControlPanel, false, round));
                return;
            }
            sender.Stop();
            WriteSummaryAndClose();
        }

        // Runs inside WinUI's frame tick after it has raised the Loaded events of that tick
        private void AddLateRows(object? sender, object e)
        {
            CompositionTarget.Rendering -= AddLateRows;
            AddRows(LatePanel, true, _round);
        }

        private void AddRows(StackPanel panel, bool late, int round)
        {
            panel.Children.Clear();
            int i;
            for (i = 0; i < RowsPerRound; i++)
            {
                SKXamlCanvas canvas = new SKXamlCanvas();
                canvas.Height = 40;
                Row row = new Row();
                row.Name = (late ? "late" : "control") + " r" + round + " #" + i;
                row.Late = late;
                _rows[canvas] = row;
                canvas.PaintSurface += Canvas_PaintSurface;
                canvas.Loaded += Canvas_Loaded;
                panel.Children.Add(canvas);
            }
        }

        private void Canvas_Loaded(object sender, RoutedEventArgs e)
        {
            SKXamlCanvas canvas = (SKXamlCanvas)sender;
            Row row = _rows[canvas];
            row.LoadedSeen = true;
            Log(row.Name + " Loaded: Dpi=" + canvas.Dpi);
            if (row.Late && _round == Rounds && !_held)
            {
                _held = true;
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, () =>
                {
                    Log("Holding the UI thread for " + HoldMilliseconds + " ms; the late rows show their first bitmap");
                    System.Threading.Thread.Sleep(HoldMilliseconds);
                });
            }
        }

        private void Canvas_PaintSurface(object? sender, SKPaintSurfaceEventArgs e)
        {
            SKXamlCanvas canvas = (SKXamlCanvas)sender!;
            Row row = _rows[canvas];
            double scale = canvas.XamlRoot != null ? canvas.XamlRoot.RasterizationScale : double.NaN;
            bool wrong = canvas.Dpi != scale;
            row.Paints++;
            if (row.Paints == 1)
                row.FirstPaintWrongScale = wrong;
            Log(row.Name + " paint " + row.Paints + ": Loaded=" + row.LoadedSeen + " Dpi=" + canvas.Dpi
                + " XamlRoot.RasterizationScale=" + scale + " bitmap=" + e.Info.Width + "x" + e.Info.Height
                + " ActualSize=" + canvas.ActualWidth + "x" + canvas.ActualHeight + (wrong ? "  <-- wrong scale" : ""));

            // A frame and a cross whose corners touch the canvas's corners when it is drawn at full size
            SKCanvas c = e.Surface.Canvas;
            c.Clear(SKColors.White);
            using (SKPaint paint = new SKPaint())
            {
                paint.Color = row.Late ? SKColors.Firebrick : SKColors.SeaGreen;
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = 4;
                paint.IsAntialias = true;
                c.DrawRect(2, 2, e.Info.Width - 4, e.Info.Height - 4, paint);
                c.DrawLine(0, 0, e.Info.Width, e.Info.Height, paint);
                c.DrawLine(e.Info.Width, 0, 0, e.Info.Height, paint);
            }
        }

        private void WriteSummaryAndClose()
        {
            int lateWrong = 0, lateTotal = 0, controlWrong = 0, controlTotal = 0;
            foreach (Row row in _rows.Values)
            {
                if (row.Late)
                {
                    lateTotal++;
                    if (row.FirstPaintWrongScale)
                        lateWrong++;
                }
                else
                {
                    controlTotal++;
                    if (row.FirstPaintWrongScale)
                        controlWrong++;
                }
            }
            Log("SUMMARY: first paint at the wrong scale: added in CompositionTarget.Rendering " + lateWrong + " of " + lateTotal
                + ", added from a DispatcherQueue callback " + controlWrong + " of " + controlTotal);
            File.WriteAllText(_logPath, _log.ToString());
            Close();
        }

        private void Log(string text)
        {
            _log.Append(_clock.ElapsedMilliseconds.ToString().PadLeft(6)).Append(" ms  ").AppendLine(text);
        }
    }
}
