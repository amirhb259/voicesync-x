# Fullscreen games: what works, what does not, and why

## Summary

| Game presentation mode | Subtitles visible? | How |
|---|---|---|
| Windowed | Yes | Top-most layered window, composed by DWM |
| Borderless / "windowed fullscreen" | Yes | Same — DWM still composes the desktop |
| DX11/DX12 "exclusive" with Windows fullscreen optimizations (default on Win10/11) | Yes in most games | Windows runs these as flip-model borderless internally |
| True exclusive fullscreen (D3D9 exclusive, FSO disabled, some Vulkan/OpenGL titles) | No — app shows a warning | Requires injection (rejected, see below) |

## How the overlay works

`OverlayWindow` is a normal Win32 top-level window created by WPF with:

- `WS_EX_LAYERED` (per-pixel transparency), `WS_EX_TRANSPARENT` (mouse clicks pass through),
  `WS_EX_NOACTIVATE` (never takes focus from the game), `WS_EX_TOOLWINDOW` (no taskbar/Alt-Tab entry);
- `HWND_TOPMOST`, re-asserted every 1.5 s while text is visible (some games re-order windows);
- fully **hidden** (not just transparent) when there is no text, so DWM can return the game to
  independent-flip presentation — a visible overlapping window forces composition, which costs
  at most one frame of latency while subtitles are on screen;
- optional `WDA_EXCLUDEFROMCAPTURE` so the overlay does not appear in streams or recordings.

Nothing touches the game process: no DLL injection, no `SetWindowsHookEx`, no reading or writing
of game memory, no graphics API hooks. This is the same category of window as a sticky-note or
the Windows volume flyout, so anti-cheat systems (Easy Anti-Cheat, BattlEye, Vanguard, VAC,
FACEIT) have nothing to flag.

## Investigation: drawing over true exclusive fullscreen

In exclusive mode the game owns the display's scan-out and DWM does not compose other windows, so
no top-level window can appear above it. The options evaluated:

1. **Inject into the game and hook `Present`/`vkQueuePresentKHR`** — what Steam, Discord, RTSS and
   GPU-vendor overlays do. Rejected: kernel anti-cheats block or flag unsigned injected modules, and
   it would put users' accounts at risk. VoiceSync X will never do this.
2. **Xbox Game Bar widget** — Game Bar can show widgets over many games, but its widgets require an
   MSIX-packaged UWP companion app and still do not render over true exclusive mode. Possible
   future addition for FSO games; it brings no gain for exclusive mode.
3. **Windows fullscreen optimizations (FSO)** — Windows 10/11 automatically run most DX11/DX12
   "exclusive fullscreen" games as flip-model borderless windows. The overlay works there without
   any action. Users who disabled FSO in a game's compatibility settings can re-enable it.
4. **Second monitor** — the Overlay tab lets you place subtitles on any display, which works with
   every presentation mode.

**Decision:** support 3 and 4, detect true exclusive mode and tell the user. Detection uses
`SHQueryUserNotificationState() == QUNS_RUNNING_D3D_FULL_SCREEN` (a documented shell API that only
reads the session's notification state) and shows an in-app banner plus a tray notification.

**Testing status:** the overlay was verified over windowed and borderless content on Windows 11.
The detection call is implemented as documented; it has not yet been checked against a game
running in true exclusive mode, because none was available on the test machine. Reports are welcome.
