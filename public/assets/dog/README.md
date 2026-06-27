# Dog Assets

Generated dog images live here.

Core state images used by the current renderer:

```text
idle.png
happy.png
sleepy.png
thinking.png
working.png
error.png
```

Extra action images kept for later interactions:

```text
wave.png
touch.png
jump.png
run.png
play.png
play_bow.png
bone.png
shy.png
yawn_sleepy.png
```

The source material is kept in `Photo/material`. Runtime imports are mirrored in `src/renderer/src/assets/dog` so Vite can bundle image URLs reliably.
