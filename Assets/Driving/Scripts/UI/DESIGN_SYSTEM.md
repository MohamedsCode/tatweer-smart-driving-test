# TATWEER Smart Driving Test: UI design system

All UI is built at runtime from `UiKit` (shapes, labels, logo, palette) and `VRMenu` (panels, buttons, focus/laser input). Don't create one-off styles; add to `UiKit` instead.

## Principles
- One message and one primary action per panel. Remove anything that doesn't help the user act.
- Short, human labels ("Slow down", "Restart", "Exit to Menu"). No filler, greetings or explanations of the obvious.
- The road comes first: in-drive UI sits in the upper periphery and only appears when it's relevant.

## Tokens
| Token | Value | Use |
|---|---|---|
| Panel | `#090D14` @ 92% + 1 px white 10% edge | every menu card |
| Text | `#F2F5FA` | titles, body |
| TextDim | `#B3BFD1` | secondary lines |
| BrandBlue | `#0055B8` | primary button fill |
| BrandLightBlue / Accent | `#009BDE` | hover, focus, progress, small accents |
| Success / Medium / High | green / amber / red | results and warning severity only |

## Type (world-space metres, cap height)
- Panel title: 0.030 to 0.036, bold, white, letter-spaced (+16) in upper case or sentence case for messages.
- Body: 0.017 to 0.022.
- Button label: 30% of the button height; bold for primary, regular for secondary.
- Never below 0.012 m at 0.9 to 1.2 m distance.

## Components
- **Primary button**: brand-blue pill; hover turns light blue. Exactly one per panel.
- **Secondary button**: transparent pill with a white 16% outline; hover fills white 16% with an accent outline.
- **Panel**: rounded 4 cm radius, a small accent bar at the top centre (omitted on the welcome card), logo footer on secondary panels only.
- **Logo**: always `UiKit.Logo` (light variant on dark surfaces, fixed 612:384 aspect). Shown once per screen.

## Placement (seated Quest 2)
- Menus open 0.9 to 1.0 m in front of where the user is looking, tilted 4 degrees.
- HUD is view-locked: speed limit at the top-left (-24 / +15 deg), instruction progress at the top-right (+23 / +15 deg), warnings at the top-centre (0 / +11 deg).
- HUD panels size to their text (warning max width 0.46 m; instruction panel 0.36 m wide).

## Motion
- Fades of 0.2 to 0.45 s, hover scale 1.03, no bouncing or sliding. Results ring and rows animate once.
