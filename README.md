# Tatweer Smart Driving Test · VR

A VR driving experience I made in under a week to showcase our company's smart driving test at GITEX 2026. You sit
in the driver's seat with a Meta Quest headset on, drive through a city inspired by Abu Dhabi, and take a short test
while an instructor talks you through it.

<p align="center">
  <img src="Docs/Media/driving.webp" alt="Driving through the city from the driver's seat, then from outside the car" width="760">
</p>

## How it plays

- **Get in and drive.** Steer by gripping the wheel and turning it with your hands, or with the thumbstick. The right
  trigger is the accelerator and the left trigger is the brake.
- **Follow the instructor.** A voice gives you five instructions, one at a time: turn right at the junction, stop at
  the red light, give way at the crossing, stop at the sign then turn left, and stop at the destination.
- **Drive like it's real.** Other cars follow the lights and keep their distance, pedestrians use the crossings, and
  you get a warning if you drift out of your lane or run a light. It even follows where you turn your head, so it
  knows whether you checked your mirrors before changing lanes.
- **Get your result.** At the end you see how many instructions you passed, and you can go again.

## The city

<p align="center">
  <img src="Docs/Media/scenery.webp" alt="Flying over the city: towers, the grand mosque, the heritage fort and the roads" width="760">
</p>

The streets are lined with palm trees and lit by a late-afternoon sun, with landmarks inspired by Abu Dhabi: a grand
mosque, a heritage fort, a leaning tower and a round headquarters building. Birds fly over, clouds cast shadows, and
the mirrors show real reflections of the road behind you.

## How it's built

Unity 6 with the Universal Render Pipeline and OpenXR, running on a Quest 2 at 72 Hz. Most of the city is laid out by
editor tools I wrote, so the roads, lanes, signals and scenery can be rebuilt in one go. The mirrors share a small
rendering budget so they don't cost frame rate, and editor tests check things like the steering, the traffic and the
menus automatically.
