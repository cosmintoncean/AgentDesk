# Office art

`OfficeArt` draws the whole 432x220 office into a pixel buffer. It has no WPF or WinForms dependency.

```csharp
// Once. Convert the logo to Bgra32 first (straight alpha), then copy its pixels into a uint[].
var art = new OfficeArt(logoPixels, logoWidth, logoHeight);
var bitmap = new WriteableBitmap(432, 220, 96, 96, PixelFormats.Bgra32, null);

// Every tick (about 120 ms). Show the bitmap at 864x440 with BitmapScalingMode.NearestNeighbor.
uint[] frame = art.Render(minis, view, doorOpen, tick);
bitmap.WritePixels(new Int32Rect(0, 0, 432, 220), frame, 432 * 4, 0);

// Click: window position divided by 2. Returns an index into minis, or -1.
int clicked = art.HitTest(x / 2, y / 2);
```

| Agent state | Mini |
|---|---|
| Absent | Leave it out of the list |
| Entering, leaving | `Walk` along `OfficeLayout.Route` to or from `OfficeLayout.Outside(view)`, with the door open |
| Idle | `Stand` at `OfficeLayout.Idle(agent)` |
| Busy, Waiting, Done | `Work`, `Wait`, `Done` at `OfficeLayout.Seat(agent)` with `Seated = true` |
| Second session | `Extra = true` at `OfficeLayout.Idle(agent, extra: true)`; `Badge` shows +N |

Positions are always in the unflipped layout. `FlipX` mirrors the picture. `FlipY` turns the furniture half a
turn while the walls stay at the back. Logos and text are never mirrored.

Preview on any OS: `dotnet run --project tools/ArtPreview -- Assets/comaapps-logo.png preview`
