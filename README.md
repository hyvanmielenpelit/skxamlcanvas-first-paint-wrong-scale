# SKXamlCanvas paints its first frame at scale 1 before Loaded

Minimal WinUI 3 repro for a SkiaSharp issue: an `SKXamlCanvas` that is laid out before its `Loaded` event paints its
first bitmap with `Dpi = 1`. At `Loaded` the brush is scaled by `1 / RasterizationScale`, so that bitmap is shown at
80% of the canvas's size at 125% display scaling (67% at 150%), anchored to the top-left corner, until the next repaint
runs.

Reported as https://github.com/dotnet/SkiaSharp/issues/6043.

Tested with SkiaSharp.Views.WinUI 4.159.0, Windows App SDK 2.5.1, .NET SDK 11.0.101, Windows 11.

## What it does

The app is the stock unpackaged WinUI 3 setup with one window. All the code is in `MainWindow.xaml` and
`MainWindow.xaml.cs`. Five times, 0.7 s apart, it adds 8 `SKXamlCanvas` rows to each of two columns:

- **Red, left:** rows added from a `CompositionTarget.Rendering` handler. WinUI raises `Loaded` before it runs that
  callback and lays out again after it, so these rows get a size, and their queued paint runs, one frame before their
  `Loaded`.
- **Green, right (control):** rows added from an ordinary `DispatcherQueue` callback. They are laid out and loaded in
  the same tick, before their first paint.

Each canvas logs every paint with its `Dpi` and `XamlRoot.RasterizationScale`, and its `Loaded` event. In the last
round the app holds the UI thread for 1.5 s right after the red rows' `Loaded`, as an app's own work would, so the
wrongly scaled bitmap stays on screen long enough to see. Then the app writes a summary and closes itself.

## Run it

1. Set Windows display scaling above 100% (Settings, System, Display, Scale), for example 125%.
2. `dotnet build -c Debug -p:Platform=x64` in `SKXamlCanvasDpiRepro`, then run
   `SKXamlCanvasDpiRepro\bin\x64\Debug\net10.0-windows10.0.19041.0\SKXamlCanvasDpiRepro.exe`, or press F5 in Visual
   Studio.
3. Watch the red column in the last round: its frames and crosses shrink toward the top-left corner of each row for
   1.5 s.
4. Read `%TEMP%\SKXamlCanvasDpiRepro.log`.

## Expected output

Every canvas's first paint uses the window's scale, in both columns.

## Actual output (125% scaling)

Excerpt of one run; `...` marks left-out lines.

```text
   788 ms  Window scale (XamlRoot.RasterizationScale): 1.25
   ...
   874 ms  control r1 #7 Loaded: Dpi=1.25
   913 ms  control r1 #7 paint 1: Loaded=True Dpi=1.25 XamlRoot.RasterizationScale=1.25 bitmap=419x50 ActualSize=335.20001220703125x40
   ...
   942 ms  late r1 #7 paint 1: Loaded=False Dpi=1 XamlRoot.RasterizationScale=1.25 bitmap=334x40 ActualSize=334.3999938964844x40  <-- wrong scale
   945 ms  late r1 #7 Loaded: Dpi=1.25
   951 ms  late r1 #7 paint 2: Loaded=True Dpi=1.25 XamlRoot.RasterizationScale=1.25 bitmap=417x50 ActualSize=334.3999938964844x40
   ...
  3622 ms  late r5 #0 paint 1: Loaded=False Dpi=1 XamlRoot.RasterizationScale=1.25 bitmap=334x40 ActualSize=334.3999938964844x40  <-- wrong scale
  3624 ms  late r5 #0 Loaded: Dpi=1.25
  3626 ms  Holding the UI thread for 1500 ms; the late rows show their first bitmap
  5130 ms  late r5 #0 paint 2: Loaded=True Dpi=1.25 XamlRoot.RasterizationScale=1.25 bitmap=417x50 ActualSize=334.3999938964844x40
  5132 ms  SUMMARY: first paint at the wrong scale: added in CompositionTarget.Rendering 40 of 40, added from a DispatcherQueue callback 0 of 40
```
