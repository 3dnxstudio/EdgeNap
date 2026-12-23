<p align="center"><img src="docs/icon.png" width="96" alt=""></p>

<h1 align="center">EdgeNap</h1>

<p align="center">An off switch for the Corsair XENEON EDGE, on Windows.</p>

<p align="center"><img src="docs/flyout.png" width="740" alt="The EdgeNap panel, with the screen on and off"></p>

The XENEON EDGE has no power button, and iCUE has no setting to turn it off. EdgeNap adds one next to the
clock, without touching your other monitors.

## What it does

- **Turns the screen off and on** from the notification area, a keyboard shortcut (`Ctrl + Alt + F9`), a Stream
  Deck key or a script.
- **Two ways to be off**

  | | Full standby | Black screen, touch to wake |
  |---|---|---|
  | Panel | really off | powered, backlight at 0 |
  | Comes back in | 2 to 3 seconds | an instant |
  | Wake by touching it | no, the monitor cuts its touch sensor | yes |

- **Does it by itself**, if you want: when the PC is locked, when nobody is there, or at night.
- **Night mode**: dims the backlight and warms the colors between the hours you choose.
- **Picture**: backlight, warm tone, contrast, sharpness.
- **Four fingers on the screen** turn it off (optional).
- Follows the Windows theme, accent color and language. Speaks English, French, German, Spanish, Italian, Brazilian
  Portuguese, Polish, Japanese, Korean and Simplified Chinese, and English when Windows is in another language.

It is a single 250 KB program with nothing else to install. It never connects to the internet, needs no
administrator rights, and does not go through iCUE.

<p align="center"><img src="docs/settings.png" width="640" alt="The EdgeNap settings"></p>

## Install

Get one of these from the [latest release](https://github.com/3dnxstudio/EdgeNap/releases/latest):

- `EdgeNap-x.y.z.msi` installs it for your account, with a Start menu entry.
- `EdgeNap.exe` runs from any folder.

The files are not signed, so Windows SmartScreen may warn you the first time: *More info > Run anyway*. You can also
[build them yourself](CONTRIBUTING.md), or check with GitHub's command line tool that they come from this source:

```
gh attestation verify EdgeNap.exe --repo 3dnxstudio/EdgeNap
```

Windows 11 hides new icons: drag EdgeNap out of the `^` menu to keep it in sight.

## Commands

```
EdgeNap.exe --toggle         turn the screen off, or on again
EdgeNap.exe --on | --off
EdgeNap.exe --backlight 40   0 to 100, also --contrast and --warmth
EdgeNap.exe --status         prints {"state":"on","backlight":80,...}
```

On a Stream Deck, use the *System > Open* action. *Settings > Copy the command* gives you the exact line.

## Good to know

- **Windows on that screen.** In full standby the monitor leaves Windows for a split second when it wakes up.
  Windows puts everything back, but a program may blink. The black screen mode does not do that.
- **Never stuck in the dark.** Quitting EdgeNap or shutting down the PC turns the screen back on. If something
  ever goes wrong, unplugging and replugging its USB-C cable should too; we never needed it.
- **iCUE sliders** do not move when EdgeNap changes the picture. The last one to change a value wins.
- **Warm tone** at 0 gives your color calibration back to within 1/255, the finest step the monitor accepts
  from Windows. For the exact factory colors, use *Default Color Settings* in iCUE.

## Tested with

One XENEON EDGE (`CRXED00`) over DisplayPort on an NVIDIA card, Windows 11. Other setups should work as long as
the graphics driver passes DDC/CI commands; docks and some adapters do not. If yours does or does not,
[tell us](https://github.com/3dnxstudio/EdgeNap/issues): *Settings > Copy details for a bug report* has what we
need and nothing personal.

## How it works

The monitor answers the standard DDC/CI commands (VCP code `D6` for power, `10` for the backlight). EdgeNap sends
them through Windows and checks that the monitor obeyed, because it goes quiet for up to three seconds after each
power change. What we measured is written down in [docs/monitor-notes.md](docs/monitor-notes.md).

## License

[MIT](LICENSE), by 3DNX Studio. This project is not affiliated with, or endorsed by, Corsair. CORSAIR, XENEON
EDGE and iCUE are trademarks of their owner.
