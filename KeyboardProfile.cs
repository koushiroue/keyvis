using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace keyvis
{
    public class KeyDefinition
    {
        public int VkCode { get; set; }
        public string Label { get; set; } = "";
        public string? IconPath { get; set; }
        public double WidthU { get; set; } = 1.0;
        public bool IsSpacer { get; set; } = false;
    }

    public class KeyboardProfile
    {
        private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

        public string ProfileName { get; set; } = "Default 75% ANSI";
        public List<List<KeyDefinition>> Rows { get; set; } = new();

        public void SaveToFile(string path)
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string json = JsonSerializer.Serialize(this, SerializerOptions);
            File.WriteAllText(path, json);
        }

        public static (KeyboardProfile? Profile, string? Error) LoadFromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return (null, "Profile path is empty.");

            if (!File.Exists(path))
                return (null, $"Profile file not found: {path}");

            try
            {
                string json = File.ReadAllText(path);
                var profile = JsonSerializer.Deserialize<KeyboardProfile>(json);
                if (profile == null || profile.Rows == null || profile.Rows.Count == 0)
                    return (null, "Profile file contains no keyboard rows.");

                profile.Rows = profile.Rows
                    .Where(row => row != null)
                    .Select(row => row.Where(key => key != null).ToList())
                    .Where(row => row.Count > 0)
                    .ToList();

                if (profile.Rows.Count == 0)
                    return (null, "Profile file contains no valid keys.");

                return (profile, null);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return (null, $"Failed to load profile: {ex.Message}");
            }
        }

        public static KeyboardProfile CreateDefault() => new()
        {
            ProfileName = "Default 75% ANSI",
            Rows = new()
            {
                // Function Row (15.0u total)
                new() {
                    new() { VkCode = 0x1B, Label = "Esc", WidthU = 1.0 },
                    new() { IsSpacer = true, WidthU = 1.0 },
                    new() { VkCode = 0x70, Label = "F1", WidthU = 1.0 },
                    new() { VkCode = 0x71, Label = "F2", WidthU = 1.0 },
                    new() { VkCode = 0x72, Label = "F3", WidthU = 1.0 },
                    new() { VkCode = 0x73, Label = "F4", WidthU = 1.0 },
                    new() { IsSpacer = true, WidthU = 0.5 },
                    new() { VkCode = 0x74, Label = "F5", WidthU = 1.0 },
                    new() { VkCode = 0x75, Label = "F6", WidthU = 1.0 },
                    new() { VkCode = 0x76, Label = "F7", WidthU = 1.0 },
                    new() { VkCode = 0x77, Label = "F8", WidthU = 1.0 },
                    new() { IsSpacer = true, WidthU = 0.5 },
                    new() { VkCode = 0x78, Label = "F9", WidthU = 1.0 },
                    new() { VkCode = 0x79, Label = "F10", WidthU = 1.0 },
                    new() { VkCode = 0x7A, Label = "F11", WidthU = 1.0 },
                    new() { VkCode = 0x7B, Label = "F12", WidthU = 1.0 },
                },
                // Number Row with Tilde / Backtick (15.0u total)
                new() {
                    new() { VkCode = 0xC0, Label = "~ `", WidthU = 1.0 },
                    new() { VkCode = 0x31, Label = "1", WidthU = 1.0 },
                    new() { VkCode = 0x32, Label = "2", WidthU = 1.0 },
                    new() { VkCode = 0x33, Label = "3", WidthU = 1.0 },
                    new() { VkCode = 0x34, Label = "4", WidthU = 1.0 },
                    new() { VkCode = 0x35, Label = "5", WidthU = 1.0 },
                    new() { VkCode = 0x36, Label = "6", WidthU = 1.0 },
                    new() { VkCode = 0x37, Label = "7", WidthU = 1.0 },
                    new() { VkCode = 0x38, Label = "8", WidthU = 1.0 },
                    new() { VkCode = 0x39, Label = "9", WidthU = 1.0 },
                    new() { VkCode = 0x30, Label = "0", WidthU = 1.0 },
                    new() { VkCode = 0xBD, Label = "-", WidthU = 1.0 },
                    new() { VkCode = 0xBB, Label = "=", WidthU = 1.0 },
                    new() { VkCode = 0x08, Label = "⌫", WidthU = 2.0 },
                },
                // QWERTY Row (15.0u total)
                new() {
                    new() { VkCode = 0x09, Label = "Tab", WidthU = 1.5 },
                    new() { VkCode = 0x51, Label = "Q", WidthU = 1.0 },
                    new() { VkCode = 0x57, Label = "W", WidthU = 1.0 },
                    new() { VkCode = 0x45, Label = "E", WidthU = 1.0 },
                    new() { VkCode = 0x52, Label = "R", WidthU = 1.0 },
                    new() { VkCode = 0x54, Label = "T", WidthU = 1.0 },
                    new() { VkCode = 0x59, Label = "Y", WidthU = 1.0 },
                    new() { VkCode = 0x55, Label = "U", WidthU = 1.0 },
                    new() { VkCode = 0x49, Label = "I", WidthU = 1.0 },
                    new() { VkCode = 0x4F, Label = "O", WidthU = 1.0 },
                    new() { VkCode = 0x50, Label = "P", WidthU = 1.0 },
                    new() { VkCode = 0xDB, Label = "[", WidthU = 1.0 },
                    new() { VkCode = 0xDD, Label = "]", WidthU = 1.0 },
                    new() { VkCode = 0xDC, Label = "\\", WidthU = 1.5 },
                },
                // Home Row (15.0u total)
                new() {
                    new() { VkCode = 0x14, Label = "Caps", WidthU = 1.75 },
                    new() { VkCode = 0x41, Label = "A", WidthU = 1.0 },
                    new() { VkCode = 0x53, Label = "S", WidthU = 1.0 },
                    new() { VkCode = 0x44, Label = "D", WidthU = 1.0 },
                    new() { VkCode = 0x46, Label = "F", WidthU = 1.0 },
                    new() { VkCode = 0x47, Label = "G", WidthU = 1.0 },
                    new() { VkCode = 0x48, Label = "H", WidthU = 1.0 },
                    new() { VkCode = 0x4A, Label = "J", WidthU = 1.0 },
                    new() { VkCode = 0x4B, Label = "K", WidthU = 1.0 },
                    new() { VkCode = 0x4C, Label = "L", WidthU = 1.0 },
                    new() { VkCode = 0xBA, Label = ";", WidthU = 1.0 },
                    new() { VkCode = 0xDE, Label = "'", WidthU = 1.0 },
                    new() { VkCode = 0x0D, Label = "Enter", WidthU = 2.25 },
                },
                // Shift Row (15.0u total)
                new() {
                    new() { VkCode = 0xA0, Label = "LShift", WidthU = 2.25 },
                    new() { VkCode = 0x5A, Label = "Z", WidthU = 1.0 },
                    new() { VkCode = 0x58, Label = "X", WidthU = 1.0 },
                    new() { VkCode = 0x43, Label = "C", WidthU = 1.0 },
                    new() { VkCode = 0x56, Label = "V", WidthU = 1.0 },
                    new() { VkCode = 0x42, Label = "B", WidthU = 1.0 },
                    new() { VkCode = 0x4E, Label = "N", WidthU = 1.0 },
                    new() { VkCode = 0x4D, Label = "M", WidthU = 1.0 },
                    new() { VkCode = 0xBC, Label = ",", WidthU = 1.0 },
                    new() { VkCode = 0xBE, Label = ".", WidthU = 1.0 },
                    new() { VkCode = 0xBF, Label = "/", WidthU = 1.0 },
                    new() { VkCode = 0xA1, Label = "RShift", WidthU = 2.75 },
                },
                // Bottom Modifier Row (15.0u total)
                new() {
                    new() { VkCode = 0xA2, Label = "LCtrl", WidthU = 1.25 },
                    new() { VkCode = 0x5B, Label = "Win", WidthU = 1.25 },
                    new() { VkCode = 0xA4, Label = "LAlt", WidthU = 1.25 },
                    new() { VkCode = 0x20, Label = "Space", WidthU = 6.25 },
                    new() { VkCode = 0xA5, Label = "RAlt", WidthU = 1.25 },
                    new() { VkCode = 0xFF, Label = "Fn", WidthU = 1.25 },
                    new() { VkCode = 0x5D, Label = "Menu", WidthU = 1.25 },
                    new() { VkCode = 0xA3, Label = "RCtrl", WidthU = 1.25 },
                }
            }
        };
    }

    public class KeyViewModel : INotifyPropertyChanged
    {
        private static readonly Brush IdleBg = new SolidColorBrush(Color.FromRgb(42, 45, 52));
        private static readonly Brush PressedBg = new SolidColorBrush(Color.FromRgb(0, 168, 255));
        private static readonly Brush SpacerBg = new SolidColorBrush(Color.FromRgb(28, 30, 36));
        private static readonly Brush NormalBorder = new SolidColorBrush(Color.FromRgb(85, 90, 100));
        private static readonly Brush SelectedBorder = new SolidColorBrush(Color.FromRgb(255, 185, 0));

        private bool _isPressed;
        private bool _isSelected;
        private bool _isEditMode;
        private ImageSource? _iconImage;

        public KeyDefinition Model { get; }

        public KeyViewModel(KeyDefinition model)
        {
            Model = model;
            _iconImage = LoadImage(model.IconPath);
        }

        public string Label
        {
            get => Model.Label;
            set { Model.Label = value; OnPropertyChanged(); }
        }

        public double WidthU
        {
            get => Model.WidthU;
            set
            {
                double clamped = Math.Clamp(Math.Round(value, 2), 0.25, 15.0);
                Model.WidthU = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PixelWidth));
            }
        }

        [JsonIgnore]
        public double PixelWidth => Math.Max(8.0, (Model.WidthU * 52.0) - 4.0);

        public int VkCode
        {
            get => Model.VkCode;
            set
            {
                Model.VkCode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(VkCodeHex));
            }
        }

        [JsonIgnore]
        public string VkCodeHex => $"0x{Model.VkCode:X2}";

        public bool IsSpacer
        {
            get => Model.IsSpacer;
            set
            {
                Model.IsSpacer = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(BackgroundBrush));
                OnPropertyChanged(nameof(KeyOpacity));
                OnPropertyChanged(nameof(IsHitAllowed));
            }
        }

        public string? IconPath
        {
            get => Model.IconPath;
            set
            {
                Model.IconPath = value;
                _iconImage = LoadImage(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(IconImage));
            }
        }

        [JsonIgnore]
        public ImageSource? IconImage => _iconImage;

        [JsonIgnore]
        public bool IsPressed
        {
            get => _isPressed;
            set
            {
                if (_isPressed != value)
                {
                    _isPressed = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BackgroundBrush));
                }
            }
        }

        [JsonIgnore]
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(BorderBrush));
                    OnPropertyChanged(nameof(BorderThickness));
                }
            }
        }

        [JsonIgnore]
        public bool IsEditMode
        {
            get => _isEditMode;
            set
            {
                if (_isEditMode != value)
                {
                    _isEditMode = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(KeyOpacity));
                    OnPropertyChanged(nameof(IsHitAllowed));
                }
            }
        }

        [JsonIgnore]
        public double KeyOpacity => Model.IsSpacer ? (_isEditMode ? 0.35 : 0.0) : 1.0;

        [JsonIgnore]
        public bool IsHitAllowed => !Model.IsSpacer || _isEditMode;

        [JsonIgnore]
        public Brush BackgroundBrush => Model.IsSpacer ? SpacerBg : (_isPressed ? PressedBg : IdleBg);

        [JsonIgnore]
        public Brush BorderBrush => _isSelected ? SelectedBorder : NormalBorder;

        [JsonIgnore]
        public Thickness BorderThickness => _isSelected ? new Thickness(2) : new Thickness(1);

        private static ImageSource? LoadImage(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(Path.GetFullPath(path));
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}