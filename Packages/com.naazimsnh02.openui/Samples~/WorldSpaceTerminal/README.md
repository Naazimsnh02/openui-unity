# World Space Terminal

Answers stream onto an in-game terminal: a world-space UI Toolkit panel (Unity 6.2+; older editors fall back
to a RenderTexture on a quad) in a small sci-fi room built from lit primitives (built-in render pipeline).

Open `WorldSpaceTerminal.unity` and press Play. The autopilot types a prompt, streams the answer, and moves on;
the HUD buttons pick an item, **Camera** toggles the slow orbit.

- **Outfitter** is a built-in program that talks to the game: `Query("get_inventory")` reads stock from C#,
  **Buy** runs `Mutation("buy_item")` and spends credits, and a Slider bound to `$hue` recolors the 3D hologram
  through `Session.StateChanged`, with no model round trip.
- The other items replay recorded `claude-opus-5-5` answers. With an `ANTHROPIC_API_KEY` the HUD also shows an
  **Ask Claude** field for live questions.

The panel is display-only here (no world-space pointer input is configured).
