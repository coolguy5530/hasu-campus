# A movie song's camera

The game has no recording of the movie's songs. Their shows on main play the film's camera, set, cues and music with
the stage empty; the dancers reconstructed from the film (the pose detection, naming, placing and fitting tools, and
the players that drew them) live on the `film-dance` branch (the user, 2026-12-28). These are the camera's own tools.
Keep the movie and its frames private, in `Local/`.

- `song.py`: a song's fixed facts: where it is in the supplied cut, its takes' first frames, its cast.
- `wire.py`: reads a take's keys back out of `HanaSakebaCamera.cs` and draws the stage's outline over a movie frame
  through that take's camera, without a Unity run.
- `solve.py`: fits a camera key to points of the field stage marked on a film frame (least squares), printing the key
  for `HanaSakebaCamera.cs` and each point's residual.

```sh
uv run --no-project --with numpy --with scipy python -I tools/movie/solve.py marks.json
```
