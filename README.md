# keyvis

Lightweight, portable Windows keyboard visualizer built with Rust and `eframe`/`egui`.

## Features
- Global low-level keyboard hook (`WH_KEYBOARD_LL`) for real-time key visualization
- Custom borderless rounded window with minimize, close, and drag-to-move
- Hamburger menu (`☰`) for saving/loading `.json` profiles, setting/resetting the startup default, and **Always on Top**
- Inline **Edit Layout** mode for labels, widths (`u`), virtual-key codes (manual hex or **Capture Key**), spacer gaps, keycap icons, and row/key management
- Portable-first configuration (`settings.json` and `default-profile.json` next to the executable)

## Build & Run
- **CLI**: `cargo run --release`
- **Visual Studio**: Use **File -> Open -> Folder...** on this directory and build/run with the configured `Cargo.toml` tasks.