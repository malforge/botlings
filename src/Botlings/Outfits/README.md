# Making an outfit

An outfit dresses every botling on the strip: something drawn over each botling, and optionally new looks for the
drones that orbit a botling while its subagents work. An outfit is a folder of PNG pictures and one small JSON file.
It cannot run anything, link anywhere or change how botlings move.

Put the folder in your outfits folder (**Open outfits folder** in the strip's menu) and pick it from **Outfit** in the
same menu. Changes to the files show up within a few seconds.

## Files

| File | Required | What it is |
|---|---|---|
| `outfit.json` | yes | The outfit's name and settings, below. |
| `overlay.png` | yes | Drawn over each botling. |
| `tint.png` | no | A mask for `overlay.png`: where it is opaque, the botling's own colour is laid over the overlay. |
| `drone.png` | no | What each drone looks like instead of the built-in one. |
| `drone-tint.png` | no | A mask for `drone.png`, like `tint.png`. |
| `drone-1.png` … `drone-8.png` | no | Several drone looks instead of one, taken in turn: the first subagent gets `drone-1.png`, the next `drone-2.png`, and so on round. Numbering stops at the first missing number. When these exist, `drone.png` is not used. |
| `drone-1-tint.png` … | no | A mask for each numbered drone picture. |

Every picture must be a real PNG, at most 1024 pixels on each side and 2 MB.

## Sizes

- `overlay.png` and `tint.png` cover the area above the botling's name tag: 104 by 84 units. Draw at 208 by 168
  pixels. The botling's head sits in the middle, from about 8 units down to 68.
- A drone picture is shown 11 units tall, with its width following the picture's shape. Draw a frame at about 48 by
  52 pixels. The drone's centre is half a unit above the middle of the picture.

## Animation

A drone picture can be a strip of frames side by side, all the same width. Say how many and how fast in
`outfit.json`. Each drone starts at its own point in the strip, so a botling's drones never move in step. With
`droneFrames` of 16 and frames 48 pixels wide, the picture is 768 by 52 pixels.

## outfit.json

```json
{
  "name": "Santa hats",
  "author": "Botlings",
  "tintOpacity": 0.75,
  "droneFrames": 16,
  "droneFps": 8
}
```

| Key | Default | Meaning |
|---|---|---|
| `name` | the folder's name | Shown in the menu, at most 32 characters. |
| `author` | none | Who made it. |
| `tintOpacity` | 0.6 | How strongly the botling's colour shows through the masks, from 0 to 1. |
| `droneFrames` | 1 | Frames side by side in each drone picture, 1 to 32. |
| `droneFps` | 0 | Frames per second, up to 30. 0 shows the first frame only. |

## Example

The `santa` outfit that comes with Botlings uses all of it: a hat with a colour mask for its pompom, and six bauble
pictures in fixed colours, each a strip of 16 frames whose glitter shimmers and catches the light.
