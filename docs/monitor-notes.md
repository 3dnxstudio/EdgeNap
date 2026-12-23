# What we measured on the XENEON EDGE

One unit, `CRXED00`, DisplayPort, NVIDIA card, Windows 11, December 2026. Corrections are welcome.

## DDC/CI

Capabilities string: `model(RTK) mccs_ver(2.2) vcp(... 10 12 14(...) 16 18 1A ... 87 ... D6(01 04 05) DF FD FF)`

| VCP code | Meaning | Range | Notes |
|---|---|---|---|
| `D6` | Power | 1 on, 4 standby | Reads 2 once in standby. 5 (hard off) is offered but was not tried. |
| `10` | Backlight | 0-100 | iCUE's "Backlight", not its "Brightness". |
| `12` | Contrast | 0-100 | |
| `87` | Sharpness | 0-4 | |
| `16` `18` `1A` | Red, green, blue gain | see below | |

iCUE's "Brightness" is not reachable over DDC/CI.

### Color gains have two scales

They are **read** from 0 to 255 but **written** from 0 to 100. Writing 50 reads 127; writing 127 is taken as 100 %
and reads 255. The value read is `floor(written * 255 / 100)`, so some values cannot be reached: the gains found on
our unit (151 / 127 / 139) come back as 150 / 127 / 140.

## Standby and wake-up

- A message takes about 60 ms, and any of them can fail for no reason, the first one after a pause above all.
- Going to standby: no answer for about 0.3 s. After that the monitor answers normally, which is why it can be
  woken up.
- Waking up: about 2.4 s before it answers again. Around 1.6 s, Windows sees the monitor leave and come back.
- For a moment after waking up, it accepts values and forgets them. Always read back what you wrote.
- In standby the touch sensor (USB `27C0:0859`) is gone from Windows, so a touch cannot wake the monitor. With the
  backlight at 0 it stays there.

## Touch sensor

HID digitizer, usage page `0D`, usage `04`, up to 10 contacts in a single 54-byte report.
