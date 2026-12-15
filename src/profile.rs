use serde::{Deserialize, Serialize};
use std::fs;
use std::path::Path;

fn default_width_u() -> f64 {
    1.0
}

fn default_profile_name() -> String {
    "Default 75% ANSI".to_string()
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct KeyDefinition {
    #[serde(default)]
    pub vk_code: i32,
    #[serde(default)]
    pub label: String,
    #[serde(default)]
    pub icon_path: Option<String>,
    #[serde(default = "default_width_u")]
    pub width_u: f64,
    #[serde(default)]
    pub is_spacer: bool,
}

impl KeyDefinition {
    pub fn key(vk_code: i32, label: &str, width_u: f64) -> Self {
        Self {
            vk_code,
            label: label.to_string(),
            icon_path: None,
            width_u,
            is_spacer: false,
        }
    }

    pub fn spacer(width_u: f64) -> Self {
        Self {
            vk_code: 0,
            label: String::new(),
            icon_path: None,
            width_u,
            is_spacer: true,
        }
    }

    pub fn pixel_width(&self) -> f32 {
        ((self.width_u as f32) * 52.0 - 4.0).max(8.0)
    }

    pub fn clamp_width(&mut self, width: f64) {
        self.width_u = ((width * 100.0).round() / 100.0).clamp(0.25, 15.0);
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct KeyboardProfile {
    #[serde(default = "default_profile_name")]
    pub profile_name: String,
    #[serde(default)]
    pub rows: Vec<Vec<KeyDefinition>>,
}

impl KeyboardProfile {
    pub fn save_to_file(&self, path: &Path) -> Result<(), String> {
        if let Some(parent) = path.parent().filter(|p| !p.as_os_str().is_empty()) {
            fs::create_dir_all(parent)
                .map_err(|e| format!("Failed to create directory: {e}"))?;
        }
        let json = serde_json::to_string_pretty(self)
            .map_err(|e| format!("Failed to serialize profile: {e}"))?;
        fs::write(path, json).map_err(|e| format!("Failed to write profile: {e}"))
    }

    pub fn load_from_file(path: &Path) -> Result<Self, String> {
        if !path.exists() {
            return Err(format!("Profile file not found: {}", path.display()));
        }
        let json =
            fs::read_to_string(path).map_err(|e| format!("Failed to read profile: {e}"))?;
        let mut profile: KeyboardProfile =
            serde_json::from_str(&json).map_err(|e| format!("Invalid profile JSON: {e}"))?;

        profile.rows.retain(|row| !row.is_empty());
        if profile.rows.is_empty() {
            return Err("Profile file contains no valid keyboard rows.".to_string());
        }

        Ok(profile)
    }

    pub fn create_default() -> Self {
        use KeyDefinition as K;
        Self {
            profile_name: "Default 75% ANSI".to_string(),
            rows: vec![
                // Function Row (15.0u total)
                vec![
                    K::key(0x1B, "Esc", 1.0),
                    K::spacer(1.0),
                    K::key(0x70, "F1", 1.0),
                    K::key(0x71, "F2", 1.0),
                    K::key(0x72, "F3", 1.0),
                    K::key(0x73, "F4", 1.0),
                    K::spacer(0.5),
                    K::key(0x74, "F5", 1.0),
                    K::key(0x75, "F6", 1.0),
                    K::key(0x76, "F7", 1.0),
                    K::key(0x77, "F8", 1.0),
                    K::spacer(0.5),
                    K::key(0x78, "F9", 1.0),
                    K::key(0x79, "F10", 1.0),
                    K::key(0x7A, "F11", 1.0),
                    K::key(0x7B, "F12", 1.0),
                ],
                // Number Row (15.0u total)
                vec![
                    K::key(0xC0, "~ `", 1.0),
                    K::key(0x31, "1", 1.0),
                    K::key(0x32, "2", 1.0),
                    K::key(0x33, "3", 1.0),
                    K::key(0x34, "4", 1.0),
                    K::key(0x35, "5", 1.0),
                    K::key(0x36, "6", 1.0),
                    K::key(0x37, "7", 1.0),
                    K::key(0x38, "8", 1.0),
                    K::key(0x39, "9", 1.0),
                    K::key(0x30, "0", 1.0),
                    K::key(0xBD, "-", 1.0),
                    K::key(0xBB, "=", 1.0),
                    K::key(0x08, "⌫", 2.0),
                ],
                // QWERTY Row (15.0u total)
                vec![
                    K::key(0x09, "Tab", 1.5),
                    K::key(0x51, "Q", 1.0),
                    K::key(0x57, "W", 1.0),
                    K::key(0x45, "E", 1.0),
                    K::key(0x52, "R", 1.0),
                    K::key(0x54, "T", 1.0),
                    K::key(0x59, "Y", 1.0),
                    K::key(0x55, "U", 1.0),
                    K::key(0x49, "I", 1.0),
                    K::key(0x4F, "O", 1.0),
                    K::key(0x50, "P", 1.0),
                    K::key(0xDB, "[", 1.0),
                    K::key(0xDD, "]", 1.0),
                    K::key(0xDC, "\\", 1.5),
                ],
                // Home Row (15.0u total)
                vec![
                    K::key(0x14, "Caps", 1.75),
                    K::key(0x41, "A", 1.0),
                    K::key(0x53, "S", 1.0),
                    K::key(0x44, "D", 1.0),
                    K::key(0x46, "F", 1.0),
                    K::key(0x47, "G", 1.0),
                    K::key(0x48, "H", 1.0),
                    K::key(0x4A, "J", 1.0),
                    K::key(0x4B, "K", 1.0),
                    K::key(0x4C, "L", 1.0),
                    K::key(0xBA, ";", 1.0),
                    K::key(0xDE, "'", 1.0),
                    K::key(0x0D, "Enter", 2.25),
                ],
                // Shift Row (15.0u total)
                vec![
                    K::key(0xA0, "LShift", 2.25),
                    K::key(0x5A, "Z", 1.0),
                    K::key(0x58, "X", 1.0),
                    K::key(0x43, "C", 1.0),
                    K::key(0x56, "V", 1.0),
                    K::key(0x42, "B", 1.0),
                    K::key(0x4E, "N", 1.0),
                    K::key(0x4D, "M", 1.0),
                    K::key(0xBC, ",", 1.0),
                    K::key(0xBE, ".", 1.0),
                    K::key(0xBF, "/", 1.0),
                    K::key(0xA1, "RShift", 2.75),
                ],
                // Bottom Modifier Row (15.0u total)
                vec![
                    K::key(0xA2, "LCtrl", 1.25),
                    K::key(0x5B, "Win", 1.25),
                    K::key(0xA4, "LAlt", 1.25),
                    K::key(0x20, "Space", 6.25),
                    K::key(0xA5, "RAlt", 1.25),
                    K::key(0xFF, "Fn", 1.25),
                    K::key(0x5D, "Menu", 1.25),
                    K::key(0xA3, "RCtrl", 1.25),
                ],
            ],
        }
    }
}

