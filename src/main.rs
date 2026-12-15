#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod app;
mod hook;
mod profile;
mod settings;

use app::KeyvisApp;
use eframe::egui;

fn main() -> eframe::Result {
    let args: Vec<String> = std::env::args().skip(1).collect();

    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_title("KEYVIS")
            .with_decorations(false)
            .with_transparent(true)
            .with_resizable(false)
            .with_inner_size([800.0, 352.0]),
        ..Default::default()
    };

    eframe::run_native(
        "KEYVIS",
        options,
        Box::new(move |cc| Ok(Box::new(KeyvisApp::new(cc, args)))),
    )
}
