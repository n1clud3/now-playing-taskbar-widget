# foobar2000 taskbar widget

Shows what foobar2000 is playing on the Windows 11 taskbar, just left of the tray: title, artist and album cover.

> [!NOTE]
> This code was written with Claude Code and **has not been reviewed by the owner**. It belongs to n1clude and is released under the MIT license. Use it at your own risk.

## Features

- Follows foobar2000 through the Windows media controls, so no foobar2000 plugin is needed. Other players are ignored.
- Fits the taskbar's height, including the small taskbar setting.
- Moves with the tray, and shrinks or hides when app buttons need the space.
- Hides for fullscreen apps and when nothing is loaded in foobar2000.

| Action | Result |
|---|---|
| Click the text | Show foobar2000 |
| Click the cover | Play or pause |
| Hover | Full title, artist and album |
| Right-click | Playback controls, Start with Windows, Exit |

## Build and run

Needs Windows 11, the .NET 11 SDK and foobar2000 v2.

```powershell
dotnet publish FoobarTaskbar -c Release -o app
.\app\FoobarTaskbar.exe
```

## Limitations

- Shown on the main monitor only.
- It is a window kept on top of the taskbar, because Windows 11 has no supported way to embed one. It may blink when you click an empty part of the taskbar.
- Tested only on a 32 px taskbar at 100% scaling with the dark theme.

## License

[MIT](LICENSE)
