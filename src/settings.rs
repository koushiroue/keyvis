use crate::profile::KeyboardProfile;
use serde::{Deserialize, Serialize};
use std::env;
use std::fs;
use std::path::{Path, PathBuf};

pub const SETTINGS_FILE_NAME: &str = "settings.json";
pub const DEFAULT_PROFILE_FILE_NAME: &str = "default-profile.json";

#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct AppSettings {
    pub default_profile_path: Option<String>,
}

pub struct StartupProfileResult {
    pub profile: KeyboardProfile,
    pub source_path: Option<PathBuf>,
    pub status_message: Option<String>,
    pub can_reset_default: bool,
}

pub struct AppSettingsStore {
    pub portable_directory: PathBuf,
    pub fallback_directory: PathBuf,
    pub portable_settings_path: PathBuf,
    pub fallback_settings_path: PathBuf,
    pub portable_default_profile_path: PathBuf,
}

impl AppSettingsStore {
    pub fn new(portable_dir: Option<PathBuf>, fallback_dir: Option<PathBuf>) -> Self {
        let portable_directory = portable_dir.unwrap_or_else(|| {
            env::current_exe()
                .ok()
                .and_then(|p| p.parent().map(Path::to_path_buf))
                .unwrap_or_else(|| env::current_dir().unwrap_or_else(|_| PathBuf::from(".")))
        });

        let fallback_directory = fallback_dir.unwrap_or_else(|| {
            env::var_os("LOCALAPPDATA")
                .map(PathBuf::from)
                .unwrap_or_else(|| portable_directory.clone())
                .join("keyvis")
        });

        Self {
            portable_settings_path: portable_directory.join(SETTINGS_FILE_NAME),
            fallback_settings_path: fallback_directory.join(SETTINGS_FILE_NAME),
            portable_default_profile_path: portable_directory.join(DEFAULT_PROFILE_FILE_NAME),
            portable_directory,
            fallback_directory,
        }
    }

    pub fn load_with_source(&self) -> (AppSettings, PathBuf, bool) {
        if self.portable_settings_path.exists() {
            return (
                read_settings_file(&self.portable_settings_path),
                self.portable_directory.clone(),
                true,
            );
        }
        if self.fallback_settings_path.exists() {
            return (
                read_settings_file(&self.fallback_settings_path),
                self.fallback_directory.clone(),
                true,
            );
        }
        (AppSettings::default(), self.portable_directory.clone(), false)
    }

    pub fn load(&self) -> AppSettings {
        self.load_with_source().0
    }

    pub fn save(&self, settings: &AppSettings) -> Result<PathBuf, String> {
        if write_settings_file(&self.portable_directory, settings).is_ok() {
            return Ok(self.portable_directory.clone());
        }
        write_settings_file(&self.fallback_directory, settings)?;
        Ok(self.fallback_directory.clone())
    }

    pub fn set_default_profile(
        &self,
        settings: &mut AppSettings,
        current_profile: &KeyboardProfile,
        existing_profile_path: Option<&Path>,
    ) -> Result<(PathBuf, String), String> {
        if let Some(existing) = existing_profile_path.filter(|p| p.exists()) {
            let full_existing = absolutize(existing);
            let target_dir = self.save_with_portable_path(settings, &full_existing)?;
            let resolved = resolve_profile_path(
                settings.default_profile_path.as_deref().unwrap_or_default(),
                &target_dir,
            );
            let name = full_existing
                .file_name()
                .map(|n| n.to_string_lossy().into_owned())
                .unwrap_or_else(|| DEFAULT_PROFILE_FILE_NAME.to_string());
            return Ok((resolved, format!("Default set: {name}")));
        }

        let portable_profile = self.portable_directory.join(DEFAULT_PROFILE_FILE_NAME);
        if current_profile.save_to_file(&portable_profile).is_ok() {
            settings.default_profile_path = Some(DEFAULT_PROFILE_FILE_NAME.to_string());
            if write_settings_file(&self.portable_directory, settings).is_ok() {
                return Ok((
                    portable_profile,
                    format!("Default set: {DEFAULT_PROFILE_FILE_NAME}"),
                ));
            }
        }

        let fallback_profile = self.fallback_directory.join(DEFAULT_PROFILE_FILE_NAME);
        current_profile.save_to_file(&fallback_profile)?;
        settings.default_profile_path = Some(DEFAULT_PROFILE_FILE_NAME.to_string());
        write_settings_file(&self.fallback_directory, settings)?;
        Ok((
            fallback_profile,
            format!("Default set: {DEFAULT_PROFILE_FILE_NAME}"),
        ))
    }

    pub fn reset_default(&self, settings: &mut AppSettings) -> Result<(), String> {
        settings.default_profile_path = None;
        self.save(settings)?;
        if self.fallback_settings_path.exists() {
            let _ = write_settings_file(&self.fallback_directory, settings);
        }
        Ok(())
    }

    pub fn extract_cli_profile_path(args: &[String]) -> Option<String> {
        let mut i = 0;
        while i < args.len() {
            let arg = args[i].trim();
            if arg.is_empty() {
                i += 1;
                continue;
            }
            if arg.eq_ignore_ascii_case("--profile") || arg.eq_ignore_ascii_case("-p") {
                return args.get(i + 1).cloned();
            }
            if let Some(rest) = arg.strip_prefix("--profile=").or_else(|| arg.strip_prefix("--PROFILE=")) {
                return Some(rest.to_string());
            }
            if !arg.starts_with('-') {
                return Some(arg.to_string());
            }
            i += 1;
        }
        None
    }

    pub fn resolve_startup_profile(&self, args: &[String]) -> StartupProfileResult {
        let (settings, settings_dir, settings_exists) = self.load_with_source();
        let has_custom_default = settings
            .default_profile_path
            .as_deref()
            .is_some_and(|s| !s.trim().is_empty());

        if let Some(cli_path) = Self::extract_cli_profile_path(args) {
            let full_cli = absolutize(Path::new(&cli_path));
            match KeyboardProfile::load_from_file(&full_cli) {
                Ok(profile) => {
                    let name = full_cli
                        .file_name()
                        .map(|n| n.to_string_lossy().into_owned())
                        .unwrap_or_else(|| cli_path.clone());
                    return StartupProfileResult {
                        profile,
                        source_path: Some(full_cli),
                        status_message: Some(format!("Loaded: {name}")),
                        can_reset_default: has_custom_default,
                    };
                }
                Err(err) => {
                    let mut fallback = self.resolve_configured_or_builtin(
                        &settings,
                        &settings_dir,
                        settings_exists,
                        has_custom_default,
                    );
                    fallback.status_message = Some(err);
                    return fallback;
                }
            }
        }

        self.resolve_configured_or_builtin(
            &settings,
            &settings_dir,
            settings_exists,
            has_custom_default,
        )
    }

    fn resolve_configured_or_builtin(
        &self,
        settings: &AppSettings,
        settings_dir: &Path,
        settings_exists: bool,
        has_custom_default: bool,
    ) -> StartupProfileResult {
        if has_custom_default {
            let configured = settings.default_profile_path.as_deref().unwrap_or_default();
            let resolved = resolve_profile_path(configured, settings_dir);
            if let Ok(profile) = KeyboardProfile::load_from_file(&resolved) {
                let name = resolved
                    .file_name()
                    .map(|n| n.to_string_lossy().into_owned())
                    .unwrap_or_else(|| configured.to_string());
                return StartupProfileResult {
                    profile,
                    source_path: Some(resolved),
                    status_message: Some(format!("Default: {name}")),
                    can_reset_default: true,
                };
            }

            return StartupProfileResult {
                profile: KeyboardProfile::create_default(),
                source_path: None,
                status_message: Some("Default profile missing/invalid; using built-in 75%".to_string()),
                can_reset_default: true,
            };
        }

        if !settings_exists && self.portable_default_profile_path.exists() {
            if let Ok(profile) = KeyboardProfile::load_from_file(&self.portable_default_profile_path)
            {
                return StartupProfileResult {
                    profile,
                    source_path: Some(self.portable_default_profile_path.clone()),
                    status_message: Some(format!("Default: {DEFAULT_PROFILE_FILE_NAME}")),
                    can_reset_default: true,
                };
            }
        }

        StartupProfileResult {
            profile: KeyboardProfile::create_default(),
            source_path: None,
            status_message: None,
            can_reset_default: false,
        }
    }

    fn save_with_portable_path(
        &self,
        settings: &mut AppSettings,
        full_profile_path: &Path,
    ) -> Result<PathBuf, String> {
        settings.default_profile_path =
            Some(to_stored_profile_path(full_profile_path, &self.portable_directory));
        if write_settings_file(&self.portable_directory, settings).is_ok() {
            return Ok(self.portable_directory.clone());
        }

        settings.default_profile_path =
            Some(to_stored_profile_path(full_profile_path, &self.fallback_directory));
        write_settings_file(&self.fallback_directory, settings)?;
        Ok(self.fallback_directory.clone())
    }
}

fn absolutize(path: &Path) -> PathBuf {
    if path.is_absolute() {
        path.to_path_buf()
    } else {
        env::current_dir()
            .unwrap_or_else(|_| PathBuf::from("."))
            .join(path)
    }
}

fn to_stored_profile_path(full_profile_path: &Path, base_directory: &Path) -> String {
    if let Ok(rel) = full_profile_path.strip_prefix(base_directory) {
        return rel.to_string_lossy().into_owned();
    }
    full_profile_path.to_string_lossy().into_owned()
}

fn resolve_profile_path(configured_path: &str, base_directory: &Path) -> PathBuf {
    let p = Path::new(configured_path);
    if p.is_absolute() {
        p.to_path_buf()
    } else {
        base_directory.join(p)
    }
}

fn read_settings_file(path: &Path) -> AppSettings {
    fs::read_to_string(path)
        .ok()
        .and_then(|json| serde_json::from_str(&json).ok())
        .unwrap_or_default()
}

fn write_settings_file(directory: &Path, settings: &AppSettings) -> Result<(), String> {
    fs::create_dir_all(directory).map_err(|e| format!("Failed to create settings directory: {e}"))?;
    let path = directory.join(SETTINGS_FILE_NAME);
    let json = serde_json::to_string_pretty(settings)
        .map_err(|e| format!("Failed to serialize settings: {e}"))?;
    fs::write(path, json).map_err(|e| format!("Failed to write settings: {e}"))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::profile::KeyDefinition;

    #[test]
    fn resolves_project_settings_and_portable_relative_paths() {
        let root = env::temp_dir().join(format!("keyvis_rust_test_{}", std::process::id()));
        let _ = fs::remove_dir_all(&root);
        let portable = root.join("portable");
        let fallback = root.join("fallback");
        fs::create_dir_all(portable.join("profiles")).unwrap();
        fs::create_dir_all(&fallback).unwrap();

        let mut custom = KeyboardProfile::create_default();
        custom.profile_name = "Test 60".to_string();
        custom.rows = vec![vec![KeyDefinition::key(0x41, "A", 1.0)]];
        let custom_path = portable.join("profiles").join("test60.json");
        custom.save_to_file(&custom_path).unwrap();

        let store = AppSettingsStore::new(Some(portable.clone()), Some(fallback.clone()));
        let mut settings = AppSettings::default();
        let (resolved, status) = store
            .set_default_profile(&mut settings, &custom, Some(&custom_path))
            .unwrap();
        assert_eq!(resolved, custom_path);
        assert_eq!(status, "Default set: test60.json");
        assert_eq!(
            settings.default_profile_path.as_deref(),
            Some("profiles\\test60.json")
        );

        let startup = store.resolve_startup_profile(&[]);
        assert_eq!(startup.profile.profile_name, "Test 60");
        assert!(startup.can_reset_default);

        store.reset_default(&mut settings).unwrap();
        let reset_startup = store.resolve_startup_profile(&[]);
        assert_eq!(reset_startup.profile.profile_name, "Default 75% ANSI");
        assert!(!reset_startup.can_reset_default);

        let _ = fs::remove_dir_all(&root);
    }
}

