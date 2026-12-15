use crate::hook::GlobalKeyboardHook;
use crate::profile::{KeyDefinition, KeyboardProfile};
use crate::settings::{AppSettings, AppSettingsStore};
use eframe::egui::{self, Color32, CornerRadius, Margin, Sense, Stroke, Vec2};
use std::collections::HashMap;
use std::path::PathBuf;

const BG_WINDOW: Color32 = Color32::from_rgb(26, 28, 32);
const BORDER_WINDOW: Color32 = Color32::from_rgb(56, 61, 71);
const BG_PANEL: Color32 = Color32::from_rgb(37, 40, 48);
const BORDER_PANEL: Color32 = Color32::from_rgb(68, 73, 84);
const BG_IDLE: Color32 = Color32::from_rgb(42, 45, 52);
const BG_PRESSED: Color32 = Color32::from_rgb(0, 168, 255);
const BG_SPACER: Color32 = Color32::from_rgb(28, 30, 36);
const BORDER_KEY: Color32 = Color32::from_rgb(85, 90, 100);
const BORDER_SELECTED: Color32 = Color32::from_rgb(255, 185, 0);
const TEXT_MUTED: Color32 = Color32::from_rgb(136, 136, 136);
const TEXT_LABEL: Color32 = Color32::from_rgb(204, 204, 204);
const EDIT_GOLD: Color32 = Color32::from_rgb(255, 209, 102);

pub struct KeyvisApp {
    settings_store: AppSettingsStore,
    settings: AppSettings,
    profile: KeyboardProfile,
    current_profile_path: Option<PathBuf>,
    is_layout_dirty: bool,
    can_reset_default: bool,

    is_edit_mode: bool,
    always_on_top: bool,
    is_capturing_vk: bool,
    status_hint: String,

    selected_pos: Option<(usize, usize)>,
    edit_width_text: String,
    edit_vk_text: String,

    icon_cache: HashMap<String, Option<egui::TextureHandle>>,
    hook: Option<GlobalKeyboardHook>,
    last_window_size: Vec2,
}

impl KeyvisApp {
    pub fn new(cc: &eframe::CreationContext<'_>, startup_args: Vec<String>) -> Self {
        let mut visuals = egui::Visuals::dark();
        visuals.window_fill = BG_PANEL;
        visuals.panel_fill = BG_WINDOW;
        visuals.widgets.noninteractive.bg_fill = BG_PANEL;
        visuals.widgets.inactive.bg_fill = Color32::from_rgb(50, 54, 64);
        visuals.widgets.hovered.bg_fill = Color32::from_rgb(62, 68, 80);
        visuals.widgets.active.bg_fill = Color32::from_rgb(74, 82, 96);
        cc.egui_ctx.set_visuals(visuals);

        let settings_store = AppSettingsStore::new(None, None);
        let settings = settings_store.load();
        let startup = settings_store.resolve_startup_profile(&startup_args);

        let mut app = Self {
            settings_store,
            settings,
            profile: startup.profile,
            current_profile_path: startup.source_path,
            is_layout_dirty: false,
            can_reset_default: startup.can_reset_default,
            is_edit_mode: false,
            always_on_top: false,
            is_capturing_vk: false,
            status_hint: startup
                .status_message
                .unwrap_or_else(|| "Press any keys to visualize".to_string()),
            selected_pos: None,
            edit_width_text: String::new(),
            edit_vk_text: String::new(),
            icon_cache: HashMap::new(),
            hook: Some(GlobalKeyboardHook::start(cc.egui_ctx.clone())),
            last_window_size: Vec2::ZERO,
        };

        if !app.profile.rows.is_empty() && !app.profile.rows[0].is_empty() {
            app.select_key(0, 0);
        }

        app
    }

    pub fn desired_window_size(&self) -> Vec2 {
        let max_row_px = self
            .profile
            .rows
            .iter()
            .filter(|row| !row.is_empty())
            .map(|row| {
                row.iter()
                    .map(|k| k.pixel_width() + 4.0)
                    .sum::<f32>()
                    - 4.0
            })
            .fold(0.0_f32, f32::max);

        let min_width = if self.is_edit_mode { 720.0 } else { 260.0 };
        let width = (max_row_px + 20.0).max(min_width);
        let editor_height = if self.is_edit_mode { 76.0 } else { 0.0 };
        let rows_count = self.profile.rows.len();
        let rows_height = if rows_count == 0 {
            0.0
        } else {
            (rows_count as f32) * 50.0 - 4.0
        };
        let height = 18.0 + 24.0 + 6.0 + editor_height + rows_height + 2.0;
        Vec2::new(width.ceil(), height.ceil())
    }

    fn apply_profile(&mut self, profile: KeyboardProfile, source_path: Option<PathBuf>) {
        self.profile = profile;
        self.current_profile_path = source_path;
        self.is_layout_dirty = false;
        self.selected_pos = None;
        if !self.profile.rows.is_empty() && !self.profile.rows[0].is_empty() {
            self.select_key(0, 0);
        }
    }

    fn select_key(&mut self, row: usize, col: usize) {
        if let Some(key) = self.profile.rows.get(row).and_then(|r| r.get(col)) {
            self.selected_pos = Some((row, col));
            self.edit_width_text = format_width(key.width_u);
            self.edit_vk_text = format!("{:02X}", key.vk_code);
        }
    }

    fn selected_key_mut(&mut self) -> Option<&mut KeyDefinition> {
        let (r, c) = self.selected_pos?;
        self.profile.rows.get_mut(r)?.get_mut(c)
    }

    fn poll_hook(&mut self) {
        if let Some(vk) = self.hook.as_ref().and_then(|h| h.take_captured_vk()) {
            if let Some(key) = self.selected_key_mut() {
                key.vk_code = vk;
                self.edit_vk_text = format!("{vk:02X}");
                self.is_layout_dirty = true;
            }
            self.is_capturing_vk = false;
        }
    }

    fn load_icon(
        icon_cache: &mut HashMap<String, Option<egui::TextureHandle>>,
        ctx: &egui::Context,
        path: &str,
    ) -> Option<egui::TextureHandle> {
        if let Some(cached) = icon_cache.get(path) {
            return cached.clone();
        }

        let texture = image::open(path).ok().map(|img| {
            let rgba = img.to_rgba8();
            let size = [rgba.width() as usize, rgba.height() as usize];
            let color_image = egui::ColorImage::from_rgba_unmultiplied(size, rgba.as_raw());
            ctx.load_texture(path, color_image, egui::TextureOptions::LINEAR)
        });

        icon_cache.insert(path.to_string(), texture.clone());
        texture
    }

    fn save_profile(&mut self) {
        let dialog = rfd::FileDialog::new()
            .add_filter("JSON Profile", &["json"])
            .set_file_name("my-keyboard-profile.json")
            .set_directory(&self.settings_store.portable_directory);

        if let Some(path) = dialog.save_file() {
            if let Some(stem) = path.file_stem().map(|s| s.to_string_lossy().into_owned()) {
                if self.profile.profile_name == "Default 75% ANSI"
                    || self.profile.profile_name == "Custom Profile"
                {
                    self.profile.profile_name = stem;
                }
            }
            match self.profile.save_to_file(&path) {
                Ok(()) => {
                    let name = path
                        .file_name()
                        .map(|n| n.to_string_lossy().into_owned())
                        .unwrap_or_default();
                    self.current_profile_path = Some(path);
                    self.is_layout_dirty = false;
                    self.status_hint = format!("Saved: {name}");
                }
                Err(err) => self.status_hint = err,
            }
        }
    }

    fn load_profile(&mut self) {
        let dialog = rfd::FileDialog::new()
            .add_filter("JSON Profile", &["json"])
            .set_directory(&self.settings_store.portable_directory);

        if let Some(path) = dialog.pick_file() {
            match KeyboardProfile::load_from_file(&path) {
                Ok(loaded) => {
                    let name = path
                        .file_name()
                        .map(|n| n.to_string_lossy().into_owned())
                        .unwrap_or_default();
                    self.apply_profile(loaded, Some(path));
                    self.status_hint = format!("Loaded: {name}");
                }
                Err(err) => self.status_hint = err,
            }
        }
    }

    fn set_default(&mut self) {
        let existing = if !self.is_layout_dirty {
            self.current_profile_path.as_deref()
        } else {
            None
        };

        match self
            .settings_store
            .set_default_profile(&mut self.settings, &self.profile, existing)
        {
            Ok((resolved, msg)) => {
                self.current_profile_path = Some(resolved);
                self.is_layout_dirty = false;
                self.can_reset_default = true;
                self.status_hint = msg;
            }
            Err(err) => self.status_hint = err,
        }
    }

    fn reset_default(&mut self) {
        match self.settings_store.reset_default(&mut self.settings) {
            Ok(()) => {
                self.apply_profile(KeyboardProfile::create_default(), None);
                self.can_reset_default = false;
                self.status_hint = "Default reset to built-in 75% ANSI".to_string();
            }
            Err(err) => self.status_hint = err,
        }
    }

    fn render_top_bar(&mut self, ctx: &egui::Context, ui: &mut egui::Ui) {
        let bar_response = ui
            .horizontal(|ui| {
                ui.set_height(22.0);
                ui.menu_button("☰", |ui| {
                    if ui.button("Save Profile...").clicked() {
                        ui.close_menu();
                        self.save_profile();
                    }
                    if ui.button("Load Profile...").clicked() {
                        ui.close_menu();
                        self.load_profile();
                    }
                    if ui.button("Set as Default").clicked() {
                        ui.close_menu();
                        self.set_default();
                    }
                    if ui
                        .add_enabled(self.can_reset_default, egui::Button::new("Reset Default"))
                        .clicked()
                    {
                        ui.close_menu();
                        self.reset_default();
                    }
                    ui.separator();
                    if ui.checkbox(&mut self.always_on_top, "Always on Top").changed() {
                        let level = if self.always_on_top {
                            egui::WindowLevel::AlwaysOnTop
                        } else {
                            egui::WindowLevel::Normal
                        };
                        ctx.send_viewport_cmd(egui::ViewportCommand::WindowLevel(level));
                    }
                });

                let edit_label = egui::RichText::new("Edit Layout")
                    .color(EDIT_GOLD)
                    .strong();
                if ui.checkbox(&mut self.is_edit_mode, edit_label).changed() {
                    self.is_capturing_vk = false;
                    if let Some(hook) = &self.hook {
                        hook.set_capturing_vk(false);
                    }
                    self.status_hint = if self.is_edit_mode {
                        "Click any keycap below to edit".to_string()
                    } else {
                        "Press any keys to visualize".to_string()
                    };
                    if self.is_edit_mode && self.selected_pos.is_none() {
                        self.select_key(0, 0);
                    }
                }

                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    let close_btn = egui::Button::new(
                        egui::RichText::new("✕").color(Color32::WHITE).size(12.0),
                    )
                    .fill(Color32::TRANSPARENT)
                    .min_size(Vec2::new(22.0, 20.0));
                    if ui.add(close_btn).on_hover_text("Close").clicked() {
                        ctx.send_viewport_cmd(egui::ViewportCommand::Close);
                    }

                    let min_btn = egui::Button::new(
                        egui::RichText::new("─").color(TEXT_LABEL).size(12.0),
                    )
                    .fill(Color32::TRANSPARENT)
                    .min_size(Vec2::new(22.0, 20.0));
                    if ui.add(min_btn).on_hover_text("Minimize").clicked() {
                        ctx.send_viewport_cmd(egui::ViewportCommand::Minimized(true));
                    }

                    let drag_space = ui.available_width().max(20.0);
                    let hint_resp = ui.add_sized(
                        [drag_space, 20.0],
                        egui::Label::new(
                            egui::RichText::new(&self.status_hint)
                                .color(TEXT_MUTED)
                                .size(11.0),
                        )
                        .truncate()
                        .sense(Sense::drag()),
                    );
                    if hint_resp.drag_started() {
                        ctx.send_viewport_cmd(egui::ViewportCommand::StartDrag);
                    }
                });
            })
            .response;

        if bar_response.interact(Sense::drag()).drag_started() {
            ctx.send_viewport_cmd(egui::ViewportCommand::StartDrag);
        }
    }

    fn render_editor_panel(&mut self, ui: &mut egui::Ui) {
        egui::Frame::new()
            .fill(BG_PANEL)
            .stroke(Stroke::new(1.0_f32, BORDER_PANEL))
            .corner_radius(CornerRadius::same(6))
            .inner_margin(Margin::symmetric(10, 8))
            .show(ui, |ui| {
                ui.horizontal(|ui| {
                    ui.label(egui::RichText::new("Label:").color(TEXT_LABEL));
                    if let Some((r, c)) = self.selected_pos {
                        if let Some(key) = self.profile.rows.get_mut(r).and_then(|row| row.get_mut(c)) {
                            if ui
                                .add_sized([92.0, 20.0], egui::TextEdit::singleline(&mut key.label))
                                .changed()
                            {
                                self.is_layout_dirty = true;
                            }
                        }
                    } else {
                        let mut empty = String::new();
                        ui.add_enabled(false, egui::TextEdit::singleline(&mut empty).desired_width(92.0));
                    }

                    ui.add_space(6.0);
                    ui.label(egui::RichText::new("Width (u):").color(TEXT_LABEL));
                    if ui.button("-").clicked() {
                        if let Some((r, c)) = self.selected_pos {
                            if let Some(key) = self.profile.rows.get_mut(r).and_then(|row| row.get_mut(c)) {
                                key.clamp_width(key.width_u - 0.25);
                                self.is_layout_dirty = true;
                                self.edit_width_text = format_width(key.width_u);
                            }
                        }
                    }
                    let w_resp = ui.add_sized(
                        [44.0, 20.0],
                        egui::TextEdit::singleline(&mut self.edit_width_text),
                    );
                    if w_resp.lost_focus()
                        || (w_resp.has_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter)))
                    {
                        if let Ok(parsed) = self.edit_width_text.trim().parse::<f64>() {
                            if let Some((r, c)) = self.selected_pos {
                                if let Some(key) = self.profile.rows.get_mut(r).and_then(|row| row.get_mut(c)) {
                                    if (key.width_u - parsed).abs() > f64::EPSILON {
                                        key.clamp_width(parsed);
                                        self.is_layout_dirty = true;
                                    }
                                    self.edit_width_text = format_width(key.width_u);
                                }
                            }
                        }
                    }
                    if ui.button("+").clicked() {
                        if let Some((r, c)) = self.selected_pos {
                            if let Some(key) = self.profile.rows.get_mut(r).and_then(|row| row.get_mut(c)) {
                                key.clamp_width(key.width_u + 0.25);
                                self.is_layout_dirty = true;
                                self.edit_width_text = format_width(key.width_u);
                            }
                        }
                    }

                    ui.add_space(6.0);
                    ui.label(egui::RichText::new("VK Hex:").color(TEXT_LABEL));
                    let vk_resp = ui.add_sized(
                        [42.0, 20.0],
                        egui::TextEdit::singleline(&mut self.edit_vk_text),
                    );
                    if vk_resp.lost_focus()
                        || (vk_resp.has_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter)))
                    {
                        let cleaned = self
                            .edit_vk_text
                            .trim()
                            .trim_start_matches("0x")
                            .trim_start_matches("0X");
                        if let Ok(vk) = i32::from_str_radix(cleaned, 16) {
                            if let Some((r, c)) = self.selected_pos {
                                if let Some(key) = self.profile.rows.get_mut(r).and_then(|row| row.get_mut(c)) {
                                    if key.vk_code != vk {
                                        key.vk_code = vk;
                                        self.is_layout_dirty = true;
                                    }
                                    self.edit_vk_text = format!("{vk:02X}");
                                }
                            }
                        }
                    }

                    let capture_text = if self.is_capturing_vk {
                        "Press a key..."
                    } else {
                        "Capture Key"
                    };
                    if ui.button(capture_text).clicked() && self.selected_pos.is_some() {
                        self.is_capturing_vk = !self.is_capturing_vk;
                        if let Some(hook) = &self.hook {
                            hook.set_capturing_vk(self.is_capturing_vk);
                        }
                    }

                    ui.add_space(6.0);
                    if let Some((r, c)) = self.selected_pos {
                        if let Some(key) = self.profile.rows.get_mut(r).and_then(|row| row.get_mut(c)) {
                            if ui.checkbox(&mut key.is_spacer, "Spacer Gap").changed() {
                                self.is_layout_dirty = true;
                            }
                        }
                    }
                });

                ui.add_space(4.0);
                ui.horizontal(|ui| {
                    if ui.button("Set Icon...").clicked() && self.selected_pos.is_some() {
                        if let Some(path) = rfd::FileDialog::new()
                            .add_filter("Image Files", &["png", "ico", "jpg", "jpeg", "bmp"])
                            .pick_file()
                        {
                            let path_str = path.to_string_lossy().into_owned();
                            if let Some(key) = self.selected_key_mut() {
                                key.icon_path = Some(path_str);
                                self.is_layout_dirty = true;
                            }
                        }
                    }
                    if ui.button("Clear Icon").clicked() {
                        if let Some(key) = self.selected_key_mut() {
                            key.icon_path = None;
                            self.is_layout_dirty = true;
                        }
                    }

                    ui.add_space(8.0);
                    if ui.button("◀ Move").clicked() {
                        if let Some((r, c)) = self.selected_pos {
                            if c > 0 {
                                self.profile.rows[r].swap(c, c - 1);
                                self.selected_pos = Some((r, c - 1));
                                self.is_layout_dirty = true;
                            }
                        }
                    }
                    if ui.button("Move ▶").clicked() {
                        if let Some((r, c)) = self.selected_pos {
                            if c + 1 < self.profile.rows[r].len() {
                                self.profile.rows[r].swap(c, c + 1);
                                self.selected_pos = Some((r, c + 1));
                                self.is_layout_dirty = true;
                            }
                        }
                    }

                    ui.add_space(8.0);
                    if ui.button("+ Add Key").clicked() {
                        let target_row = self
                            .selected_pos
                            .map(|(r, _)| r)
                            .or_else(|| self.profile.rows.len().checked_sub(1));
                        if let Some(r) = target_row {
                            let insert_col = self
                                .selected_pos
                                .map(|(_, c)| (c + 1).min(self.profile.rows[r].len()))
                                .unwrap_or(self.profile.rows[r].len());
                            self.profile.rows[r].insert(insert_col, KeyDefinition::key(0x41, "New", 1.0));
                            self.is_layout_dirty = true;
                            self.select_key(r, insert_col);
                        }
                    }
                    if ui.button("Delete Key").clicked() {
                        if let Some((r, c)) = self.selected_pos {
                            if c < self.profile.rows[r].len() {
                                self.profile.rows[r].remove(c);
                                self.is_layout_dirty = true;
                                if !self.profile.rows[r].is_empty() {
                                    let next_c = c.min(self.profile.rows[r].len() - 1);
                                    self.select_key(r, next_c);
                                } else {
                                    self.selected_pos = None;
                                }
                            }
                        }
                    }

                    ui.add_space(8.0);
                    if ui.button("+ Add Row").clicked() {
                        self.profile.rows.push(vec![KeyDefinition::key(0x41, "Key", 1.0)]);
                        let new_r = self.profile.rows.len() - 1;
                        self.is_layout_dirty = true;
                        self.select_key(new_r, 0);
                    }
                    if ui.button("Delete Row").clicked() && self.profile.rows.len() > 1 {
                        if let Some((r, _)) = self.selected_pos {
                            self.profile.rows.remove(r);
                            self.is_layout_dirty = true;
                            let next_r = r.min(self.profile.rows.len() - 1);
                            if !self.profile.rows[next_r].is_empty() {
                                self.select_key(next_r, 0);
                            } else {
                                self.selected_pos = None;
                            }
                        }
                    }
                });
            });
    }

    fn render_keyboard(&mut self, ctx: &egui::Context, ui: &mut egui::Ui) {
        let mut clicked_pos: Option<(usize, usize)> = None;
        let row_count = self.profile.rows.len();

        for (r_idx, row) in self.profile.rows.iter().enumerate() {
            ui.horizontal(|ui| {
                ui.spacing_mut().item_spacing = Vec2::new(4.0, 0.0);
                for (c_idx, key) in row.iter().enumerate() {
                    let w = key.pixel_width();
                    let h = 46.0;
                    let sense = if !key.is_spacer || self.is_edit_mode {
                        Sense::click()
                    } else {
                        Sense::hover()
                    };

                    let (rect, resp) = ui.allocate_exact_size(Vec2::new(w, h), sense);

                    if self.is_edit_mode && resp.clicked() {
                        clicked_pos = Some((r_idx, c_idx));
                    }

                    if key.is_spacer && !self.is_edit_mode {
                        continue;
                    }

                    let is_selected = self.is_edit_mode && self.selected_pos == Some((r_idx, c_idx));
                    let is_pressed = !key.is_spacer
                        && key.vk_code > 0
                        && self.hook.as_ref().is_some_and(|h| h.is_pressed(key.vk_code));

                    let mut fill = if key.is_spacer {
                        BG_SPACER
                    } else if is_pressed {
                        BG_PRESSED
                    } else {
                        BG_IDLE
                    };
                    let mut border_color = if is_selected {
                        BORDER_SELECTED
                    } else {
                        BORDER_KEY
                    };

                    if key.is_spacer && self.is_edit_mode {
                        fill = Color32::from_rgba_unmultiplied(fill.r(), fill.g(), fill.b(), 90);
                        if !is_selected {
                            border_color = Color32::from_rgba_unmultiplied(
                                border_color.r(),
                                border_color.g(),
                                border_color.b(),
                                110,
                            );
                        }
                    }

                    let stroke_w = if is_selected { 2.0_f32 } else { 1.0_f32 };
                    ui.painter()
                        .rect(rect, CornerRadius::same(5), fill, Stroke::new(stroke_w, border_color), egui::StrokeKind::Inside);

                    let icon_tex = key
                        .icon_path
                        .as_deref()
                        .and_then(|p| Self::load_icon(&mut self.icon_cache, ctx, p));

                    if let Some(tex) = icon_tex {
                        let tex_size = tex.size_vec2();
                        let scale = (28.0 / tex_size.x).min(22.0 / tex_size.y).min(1.0);
                        let draw_size = tex_size * scale;
                        let icon_rect = egui::Rect::from_center_size(
                            rect.center() - Vec2::new(0.0, if key.label.is_empty() { 0.0 } else { 7.0 }),
                            draw_size,
                        );
                        ui.painter().image(
                            tex.id(),
                            icon_rect,
                            egui::Rect::from_min_max(egui::pos2(0.0, 0.0), egui::pos2(1.0, 1.0)),
                            Color32::WHITE,
                        );

                        if !key.label.is_empty() {
                            ui.painter().text(
                                rect.center() + Vec2::new(0.0, 11.0),
                                egui::Align2::CENTER_CENTER,
                                &key.label,
                                egui::FontId::proportional(11.0),
                                Color32::WHITE,
                            );
                        }
                    } else if !key.label.is_empty() {
                        ui.painter().text(
                            rect.center(),
                            egui::Align2::CENTER_CENTER,
                            &key.label,
                            egui::FontId::proportional(11.0),
                            Color32::WHITE,
                        );
                    }
                }
            });
            if r_idx + 1 < row_count {
                ui.add_space(4.0);
            }
        }

        if let Some((r, c)) = clicked_pos {
            self.select_key(r, c);
        }
    }
}

impl eframe::App for KeyvisApp {
    fn clear_color(&self, _visuals: &egui::Visuals) -> [f32; 4] {
        Color32::TRANSPARENT.to_normalized_gamma_f32()
    }

    fn update(&mut self, ctx: &egui::Context, _frame: &mut eframe::Frame) {
        self.poll_hook();

        let target_size = self.desired_window_size();
        if (target_size - self.last_window_size).length_sq() > 0.5 {
            self.last_window_size = target_size;
            ctx.send_viewport_cmd(egui::ViewportCommand::InnerSize(target_size));
        }

        egui::CentralPanel::default()
            .frame(egui::Frame::NONE)
            .show(ctx, |ui| {
                let outer_resp = egui::Frame::new()
                    .fill(BG_WINDOW)
                    .stroke(Stroke::new(1.0_f32, BORDER_WINDOW))
                    .corner_radius(CornerRadius::same(8))
                    .inner_margin(Margin::same(8))
                    .show(ui, |ui| {
                        ui.spacing_mut().item_spacing.y = 0.0;
                        self.render_top_bar(ctx, ui);
                        ui.add_space(6.0);
                        if self.is_edit_mode {
                            self.render_editor_panel(ui);
                            ui.add_space(8.0);
                        }
                        self.render_keyboard(ctx, ui);
                    })
                    .response;

                if !self.is_edit_mode && outer_resp.interact(Sense::drag()).drag_started() {
                    ctx.send_viewport_cmd(egui::ViewportCommand::StartDrag);
                }
            });
    }
}

fn format_width(w: f64) -> String {
    let s = format!("{w:.2}");
    s.trim_end_matches('0').trim_end_matches('.').to_string()
}
