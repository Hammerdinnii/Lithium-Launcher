# How the flat 2D menus get their colors

Findings for Rec Room build `20230414`, read from the installed game files and checked in the running game. They answer three questions: where the flat 2D menus take their colors from, what separates them from the older 3D menus, and how pictures are drawn.

Only names, types, and color values are listed here. No game code or game file is part of this repository. Names such as `ENNMDECGGLP` are the scrambled names that this exact build uses. They are different in every other build.

## Result

The 2D menus share one central color palette. The add-on makes a dark copy of it in memory and asks the game to use the copy. This is "Approach 1".

Recoloring every image and text in the menus one by one ("Approach 2") is not needed. It would also be risky: older 3D buttons can sit inside a themed 2D canvas, so a canvas-wide recolor would reach their icons.

## The palette

| Part | Where | What it does |
| --- | --- | --- |
| `RRUI.ThemesConfig` | `RecRoom.RRUI.Theme.Runtime.dll` | Holds the palettes in the fields `_light` and `_dark`. `Active` returns the one in use. |
| `RRUI.Theme.Palette` | Same | Color lists by role: backgrounds, text, buttons, toggles, Maker Pen tools, input fields, dropdowns, sliders, and patterns |
| `RRUI.Theme.PaletteTheme` | Same | One per menu root. Gives the palette to everything below it. |
| `RRUI.Theme.PaletteThemeReference` | Same | Base class of each themed part, such as `SurfaceTheme`, `GraphicTheme`, `LabelTheme`, `ButtonTheme`, and `ToggleTheme` |
| `ENNMDECGGLP` | `RecRoom.RRUI.Core.Runtime.dll` | The light or dark switch. `HCHAKBIHMDB` is the event that tells every menu root to apply its colors again. |

The game has a dark switch, but no dark colors. In this build `_light` and `_dark` point to the same object, `Palette_LightTheme`. Turning the game's own switch to dark changes nothing on screen.

The game saves that switch in its own settings under `RRUI_Theme`. The add-on therefore never changes it. It only raises the event.

## Some of the light colors

| Role | Light | Dark |
| --- | --- | --- |
| `PrimarySolid`, the page | `#F9F3EF` | `#16181D` |
| `SecondarySolid`, a card | `#FFFFFF` | `#22252E` |
| `InputField` | `#FFFFFF` | `#323744` |
| `MainPrimary`, text | `#393939` | `#ECEFF4` |
| `MainSecondary`, text | `#444444` | `#A8B0BE` |
| `HighlightGradient`, the orange header | `#FF7F4D` to `#E99E4B` | No change |
| `CardImageBase`, behind item pictures | `#B2A8A2` | No change |
| `CardPrimary`, orange card titles | `#B33600` | No change |

Inside the watch, the game's own color filter shows the dark page a little bluer than `#16181D`. The title screen shows it as it is.

## 2D or 3D

| | Flat 2D menus | Older 3D menus |
| --- | --- | --- |
| Root | `AGUI.StackedUI.RRUIRootScreen`, with a `PaletteTheme` | Other `AGUI.StackedUI.StackedUIFlowBase` screens |
| Buttons | `ButtonTheme`, `ToggleTheme`, `MakerPenToolTheme` | `AGUI.StackedUI.Button3DBase`, with `Button3D` and `ToggleButton3D` |
| Colors | From the palette | Set on each button and its 3D mesh |

None of the older 3D buttons that were live in the dorm and in the watch contained a themed part. The palette cannot reach them. The **Messages** screen of the watch is a good example to compare with.

## Patterns

The logo pattern on the home page and on **Enter Code** is drawn by `RRUI.UITiler`. Its shader mixes the tint with the background color, even when that background is fully transparent. A dark tint alone therefore still looks bright. The dark copy changes both colors for the three page patterns, `HomePage`, `WinterWonderlandHome`, and `DialogPage`. The pattern behind item cards and the one on the orange title screen stay as they are.

## Pictures

| What | Drawn by |
| --- | --- |
| Room pictures, profile pictures, club pictures | `RRUI.RecNetRawImage`, which is a `RawImage` |
| The avatar and the small camera picture | `RawImage` |
| Item previews in the store and the backpack | `RawImage` on `CardImageBase` |
| Icons and drawings | `Image` with white as its color, without a themed part |

None of them takes its color from a role that the dark copy changes.

## What the palette does not cover

In the 20 menu pages that were opened, the survey found no dark text without a themed part. One light surface was hard-coded: the gradient at the top of the 2D home page, `Image - MainGradient`, from `#EEB275` to `#F9F3EF`.

The add-on finds such gradients with a small check, every 0.35 seconds, and only inside live menu roots. The check took less than 3 ms. A gradient counts only when it has no themed part, is not inside a button, is not a mask or a picture, and ends in a light neutral color.

## How it is switched

1. The add-on waits until the game has loaded its palette.
2. It makes the dark copy. The game's own palette is never written to, so the original values cannot get lost.
3. It points `_light` and `_dark` to the copy and raises the game's event. Menus that open later use the copy without any extra work.
4. Switching off points both fields back to the original and raises the event again.

The add-on also remembers the color of each live element that changed, by its Unity instance number. An element that the game did not change in the meantime gets exactly that color back. Destroyed elements are forgotten.

## The color rules

They are in `src/LithiumGameplay.Core/DarkTheme.cs` and have unit tests.

- **Surfaces** change only when their saturation is at most 0.14 and their brightness is at least 0.72.
- **Text** changes only when its saturation is at most 0.18 and its brightness is at most 0.55.
- **Transparency** is always kept. Colors with an alpha of 0.01 or less stay as they are.
- **Accent colors** and backgrounds with a colored gradient stay as they are.
- **Buttons** are judged as a whole. Dark text stays dark on a colored button. A light button whose colored text would be unreadable on dark keeps its light look.

## Known limits

- Room and store cards show less of a highlight under the mouse than on the light page. The highlight is a dark, see-through color, and the rules above only change light surfaces.
- Orange text on dark cards and on outlined buttons, such as **View Controls**, has less contrast than on the light page. The rules above keep accent colors, so it was left as it is.
- The Maker Pen menu was checked by placing it in front of the camera, not by holding the pen.
- VR was not tested. The same palette is used there.
- Event, club, and chat pages were checked without content, because there was none on the account.
