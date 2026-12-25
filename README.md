# Now-playing taskbar widget

Shows what foobar2000, YouTube Music in Chrome or another player is playing on the Windows 11 taskbar, just left of the tray: title, artist and album cover.

> [!NOTE]
> This code was written with Claude Code and **has not been reviewed by the owner**. It belongs to n1clude and is released under the MIT license. Use it at your own risk.

## Features

- Works with players that show up in the Windows media controls, with no plugin or browser extension. Tested with foobar2000 and Chrome.
- Shows the player that started last. When it pauses, another one that is still playing takes over.
- Fits the taskbar's height, including the small taskbar setting.
- Moves with the tray, and shrinks or hides when app buttons need the space.
- Hides for fullscreen apps and when no player has a track.

| Action | Result |
|---|---|
| Click the text | Show the player |
| Click the cover | Play or pause |
| Hover | Full title, artist and album |
| Right-click | Playback controls, Start with Windows, Exit |

## Download

Get the zip from [Releases](https://github.com/n1clud3/now-playing-taskbar-widget/releases), extract the whole folder and run `NowPlayingWidget.exe`. It needs 64-bit Windows 11 and the [.NET 11 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/11.0).

## Build and run

Needs Windows 11 and the .NET 11 SDK.

```powershell
dotnet publish NowPlayingWidget -c Release -o app
.\app\NowPlayingWidget.exe
```

## Limitations

- Browsers report any audio or video, so a regular YouTube video shows up too.
- Clicking the text opens the right browser window, but cannot switch to the tab that is playing.
- Shown on the main monitor only.
- It is a window kept on top of the taskbar, because Windows 11 has no supported way to embed one. It may blink when you click an empty part of the taskbar.
- Tested on the small (32 px) and default-height taskbar, with the dark theme. Other display scaling and the light theme are untested.

## Versioning

Versions are `<release>.<patch>`, and the patch is left out when there is none: 2, then 2.1 for fixes, then 3. Versions 1.0.0 and 1.1.0 came before this scheme.

## License

[MIT](LICENSE)
