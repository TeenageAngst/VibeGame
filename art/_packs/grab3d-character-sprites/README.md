# Grab3D — Character Sprites, 8 Directions

Source: https://grab3d.com/sprites/character-sprites/
License: CC0 1.0 (see LICENSE.txt)
20 character ZIPs, one per character. The game extracts only the 2x
walk and idle sheets for the android into
art/_generated/clean/android/.

To swap the player character: extract
sheets/2x/<slug>_iso_walk.png and sheets/2x/<slug>_iso_idle.png from
that character's ZIP into art/_generated/clean/<slug>/, then change
Grab3dCharacter.Build("android") to the new slug.
