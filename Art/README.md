# Office art

`OfficeArt` draws the whole 432x252 office into a pixel buffer. It has no WPF or WinForms dependency.

```csharp
// Once. Convert the logo to Bgra32 first (straight alpha), then copy its pixels into a uint[].
var art = new OfficeArt(logoPixels, logoWidth, logoHeight);
var bitmap = new WriteableBitmap(432, 252, 96, 96, PixelFormats.Bgra32, null);

// Every tick (about 120 ms). Show the bitmap at 864x504 with BitmapScalingMode.NearestNeighbor.
uint[] frame = art.Render(minis, view, doorOpen, tick, Ambience.At(DateTime.Now, decorations: true), boardRows);
bitmap.WritePixels(new Int32Rect(0, 0, 432, 252), frame, 432 * 4, 0);

// Click: window position divided by 2. Returns an index into minis, or -1.
int clicked = art.HitTest(x / 2, y / 2);
```

| Agent state | Mini |
|---|---|
| Absent | Leave it out of the list |
| Entering, leaving | `Walk` along `OfficeLayout.Route` to or from `OfficeLayout.Outside`, with the door open |
| Idle | `Stand` at `OfficeLayout.Idle(agent)` |
| Busy, Waiting, Done | `Work`, `Wait`, `Done` at `OfficeLayout.Seat(agent)` with `Seated = true` |
| Ollama busy | `Type` at its seat with `Seated = true` |
| ComfyUI busy | `Paint`, `Retouch` or `Film` at its seat, standing |
| Out of usage | `Game`, `Phone` or `Sleep` at the seat |
| Idle pastimes | `Sit`, `Phone`, `Sleep` with `Couch = true` at `OfficeLayout.Sofa`; `Coffee`, `Gaze`, `Stretch`, `Phone` standing; `Read`, `Notes`, `Recite` for the writer and `Sketch`, `Snap`, `Frame` for the artist |
| Second session | `Extra = true` at `OfficeLayout.Idle(agent, extra: true)`; `Badge` shows +N |
| Test or CI result | `Mood` = `Cheer` or `Slump` for a few seconds |
| Project at the desk | `Plate`, shown while seated |

`Ambience` sets the sky by hour and the seasonal decorations. `boardRows` fills the whiteboard, one row per agent, and
`HitsBoard` tells whether a click landed on it.

Positions are always in the unflipped layout. `FlipX` mirrors the picture. Logos and text are never mirrored.

Preview on any OS: `dotnet run --project tools/ArtPreview -- Assets/comaapps-logo.png preview`
