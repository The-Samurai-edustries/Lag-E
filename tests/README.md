# Lag-E tests

`build.bat` builds `tests/lagtest.exe` next to the app.

- `lagtest.exe logic`: 44 checks on made-up networks (Week and Gamer included). No admin.
- `lagtest.exe shot out.png 1280 720 [now|week|gamer] [click]`: a picture of the real window filled with made-up data.
  `click` presses every button. No admin. (The README screenshots come from this.)
- `lagtest.exe down out.txt 50000000`: counts one real download and compares. Needs admin, uses that much data.
- `lagtest.exe live out.txt`: quiet stretch, download, upload, five downloads at once. Needs admin, uses about 350 MB.
