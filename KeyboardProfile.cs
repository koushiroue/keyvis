using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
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
    }

    public class KeyboardProfile
    {
        public string ProfileName { get; set; } = "Default";
        public List<List<KeyDefinition>> Rows { get; set; } = new();

        public static KeyboardProfile CreateDefault() => new()
        {
            ProfileName = "Default 75% ANSI Layout",
            Rows = new()
            {
                new() {
                    new() { VkCode = 0x1B, Label = "Esc", WidthU = 1 },
                    new() { VkCode = 0x70, Label = "F1", WidthU = 1 },
                    new() { VkCode = 0x71, Label = "F2", WidthU = 1 },
                    new() { VkCode = 0x72, Label = "F3", WidthU = 1 },
                    new() { VkCode = 0x73, Label = "F4", WidthU = 1 },
                    new() { VkCode = 0x74, Label = "F5", WidthU = 1 },
                    new() { VkCode = 0x75, Label = "F6", WidthU = 1 },
                    new() { VkCode = 0x76, Label = "F7", WidthU = 1 },
                    new() { VkCode = 0x77, Label = "F8", WidthU = 1 },
                    new() { VkCode = 0x78, Label = "F9", WidthU = 1 },
                    new() { VkCode = 0x79, Label = "F10", WidthU = 1 },
                    new() { VkCode = 0x7A, Label = "F11", WidthU = 1 },
                    new() { VkCode = 0x7B, Label = "F12", WidthU = 1 },
                    new() { VkCode = 0x2C, Label = "PrtScn", WidthU = 1 },
                    new() { VkCode = 0x2D, Label = "Ins", WidthU = 1 },
                    new() { VkCode = 0x2E, Label = "Del", WidthU = 1 },
                },
                new() {
                    new() { VkCode = 0xC0, Label = "`", WidthU = 1 },
                    new() { VkCode = 0x31, Label = "1", WidthU = 1 },
                    new() { VkCode = 0x32, Label = "2", WidthU = 1 },
                    new() { VkCode = 0x33, Label = "3", WidthU = 1 },
                    new() { VkCode = 0x34, Label = "4", WidthU = 1 },
                    new() { VkCode = 0x35, Label = "5", WidthU = 1 },
                    new() { VkCode = 0x36, Label = "6", WidthU = 1 },
                    new() { VkCode = 0x37, Label = "7", WidthU = 1 },
                    new() { VkCode = 0x38, Label = "8", WidthU = 1 },
                    new() { VkCode = 0x39, Label = "9", WidthU = 1 },
                    new() { VkCode = 0x30, Label = "0", WidthU = 1 },
                    new() { VkCode = 0xBD, Label = "-", WidthU = 1 },
                    new() { VkCode = 0xBB, Label = "=", WidthU = 1 },
                    new() { VkCode = 0x08, Label = "Backspace", WidthU = 2 },
                    new() { VkCode = 0x24, Label = "Home", WidthU = 1 },
                },
                new() {
                    new() { VkCode = 0x09, Label = "Tab", WidthU = 1.5 },
                    new() { VkCode = 0x51, Label = "Q", WidthU = 1 },
                    new() { VkCode = 0x57, Label = "W", WidthU = 1 },
                    new() { VkCode = 0x45, Label = "E", WidthU = 1 },
                    new() { VkCode = 0x52, Label = "R", WidthU = 1 },
                    new() { VkCode = 0x54, Label = "T", WidthU = 1 },
                    new() { VkCode = 0x59, Label = "Y", WidthU = 1 },
                    new() { VkCode = 0x55, Label = "U", WidthU = 1 },
                    new() { VkCode = 0x49, Label = "I", WidthU = 1 },
                    new() { VkCode = 0x4F, Label = "O", WidthU = 1 },
                    new() { VkCode = 0x50, Label = "P", WidthU = 1 },
                    new() { VkCode = 0xDB, Label = "[", WidthU = 1 },
                    new() { VkCode = 0xDD, Label = "]", WidthU = 1 },
                    new() { VkCode = 0xDC, Label = "\\", WidthU = 1.5 },
                    new() { VkCode = 0x23, Label = "End", WidthU = 1 },
                },
                new() {
                    new() { VkCode = 0x14, Label = "Caps", WidthU = 1.75 },
                    new() { VkCode = 0x41, Label = "A", WidthU = 1 },
                    new() { VkCode = 0x53, Label = "S", WidthU = 1 },
                    new() { VkCode = 0x44, Label = "D", WidthU = 1 },
                    new() { VkCode = 0x46, Label = "F", WidthU = 1 },
                    new() { VkCode = 0x47, Label = "G", WidthU = 1 },
                    new() { VkCode = 0x48, Label = "H", WidthU = 1 },
                    new() { VkCode = 0x4A, Label = "J", WidthU = 1 },
                    new() { VkCode = 0x4B, Label = "K", WidthU = 1 },
                    new() { VkCode = 0x4C, Label = "L", WidthU = 1 },
                    new() { VkCode = 0xBA, Label = ";", WidthU = 1 },
                    new() { VkCode = 0xDE, Label = "'", WidthU = 1 },
                    new() { VkCode = 0x0D, Label = "Enter", WidthU = 2.25 },
                    new() { VkCode = 0x21, Label = "PgUp", WidthU = 1 },
                },
                new() {
                    new() { VkCode = 0xA0, Label = "LShift", WidthU = 2.25 },
                    new() { VkCode = 0x5A, Label = "Z", WidthU = 1 },
                    new() { VkCode = 0x58, Label = "X", WidthU = 1 },
                    new() { VkCode = 0x43, Label = "C", WidthU = 1 },
                    new() { VkCode = 0x56, Label = "V", WidthU = 1 },
                    new() { VkCode = 0x42, Label = "B", WidthU = 1 },
                    new() { VkCode = 0x4E, Label = "N", WidthU = 1 },
                    new() { VkCode = 0x4D, Label = "M", WidthU = 1 },
                    new() { VkCode = 0xBC, Label = ",", WidthU = 1 },
                    new() { VkCode = 0xBE, Label = ".", WidthU = 1 },
                    new() { VkCode = 0xBF, Label = "/", WidthU = 1 },
                    new() { VkCode = 0xA1, Label = "RShift", WidthU = 1.75 },
                    new() { VkCode = 0x26, Label = "Up", WidthU = 1 },
                    new() { VkCode = 0x22, Label = "PgDn", WidthU = 1 },
                },
                new() {
                    new() { VkCode = 0xA2, Label = "Ctrl", WidthU = 1.25 },
                    new() { VkCode = 0xFF, Label = "Fn", WidthU = 1 },
                    new() { VkCode = 0x5B, Label = "Win", WidthU = 1 },
                    new() { VkCode = 0xA4, Label = "Alt", WidthU = 1.25 },
                    new() { VkCode = 0x20, Label = "Space", WidthU = 6 },
                    new() { VkCode = 0xA5, Label = "Alt", WidthU = 1.25 },
                    new() { VkCode = 0xA3, Label = "Ctrl", WidthU = 1.25 },
                    new() { VkCode = 0x25, Label = "Left", WidthU = 1 },
                    new() { VkCode = 0x28, Label = "Down", WidthU = 1 },
                    new() { VkCode = 0x27, Label = "Right", WidthU = 1 },
                }
            }
        };
    }

    public class KeyViewModel : INotifyPropertyChanged
    {
        private static readonly Brush IdleBg = new SolidColorBrush(Color.FromRgb(42, 45, 52));
        private static readonly Brush SelectedBg = new SolidColorBrush(Color.FromRgb(91, 72, 34));
        private static readonly Brush PressedBg = new SolidColorBrush(Color.FromRgb(0, 168, 255));
        private static readonly Brush IdleBorder = new SolidColorBrush(Color.FromRgb(85, 90, 100));
        private static readonly Brush SelectedBorder = new SolidColorBrush(Color.FromRgb(255, 209, 102));

        private bool _isPressed;
        private bool _isSelected;
        private string _label = "";
        private string? _iconPath;
        private ImageSource? _iconImage;

        private const double KeyUnitPixels = 48.0;
        private const double KeyMarginPixels = 4.0;

        public KeyDefinition Model { get; }
        public double PixelWidth => Model.WidthU * (KeyUnitPixels + KeyMarginPixels) - KeyMarginPixels;

        public KeyViewModel(KeyDefinition model)
        {
            Model = model;
            _label = model.Label;
            IconPath = model.IconPath;
        }

        public string Label
        {
            get => _label;
            set { _label = value; Model.Label = value; OnPropertyChanged(); }
        }

        public string? IconPath
        {
            get => _iconPath;
            set
            {
                _iconPath = value;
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
                    OnPropertyChanged(nameof(BackgroundBrush));
                    OnPropertyChanged(nameof(BorderBrush));
                }
            }
        }

        [JsonIgnore]
        public Brush BackgroundBrush => _isPressed ? PressedBg : _isSelected ? SelectedBg : IdleBg;

        [JsonIgnore]
        public Brush BorderBrush => _isSelected ? SelectedBorder : IdleBorder;

        private static ImageSource? LoadImage(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(Path.GetFullPath(path));
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}