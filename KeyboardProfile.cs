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
    [Flags]
    public enum LayerModifiers
    {
        None = 0,
        Ctrl = 1,
        Shift = 2,
        Alt = 4
    }

    public class KeyDefinition
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Id { get; set; }
        public int VkCode { get; set; }
        public string Label { get; set; } = "";
        public string? IconPath { get; set; }
        public double WidthU { get; set; } = 1.0;
    }

    public class KeyOverride
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Label { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool HasIconOverride { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? IconPath { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? VkCode { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? WidthU { get; set; }

        [JsonIgnore]
        public bool IsEmpty => Label == null && !HasIconOverride && VkCode == null && WidthU == null;
    }

    public class KeyboardLayer : INotifyPropertyChanged
    {
        private string _name = "Layer 1";

        public string Name
        {
            get => _name;
            set
            {
                if (_name == value)
                    return;

                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        public LayerModifiers Modifiers { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<int, KeyOverride> Overrides { get; set; } = new();

        [JsonPropertyName("UseCtrl")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
        public bool LegacyUseCtrl { get; set; }

        [JsonPropertyName("UseShift")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
        public bool LegacyUseShift { get; set; }

        [JsonPropertyName("UseAlt")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
        public bool LegacyUseAlt { get; set; }

        [JsonPropertyName("Rows")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
        public List<List<KeyDefinition>>? LegacyRows { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class KeyboardProfile
    {
        public string ProfileName { get; set; } = "Default";
        public List<List<KeyDefinition>> Rows { get; set; } = new();
        public List<KeyboardLayer> Layers { get; set; } = new();

        public void Normalize()
        {
            Layers ??= new List<KeyboardLayer>();
            Rows ??= new List<List<KeyDefinition>>();

            // Migrate legacy profile where Rows lived on Layers[0]
            if (Rows.Count == 0)
            {
                if (Layers.Count > 0 && Layers[0].LegacyRows is { Count: > 0 } legacyBaseRows)
                    Rows = legacyBaseRows;
                else
                    Rows = CreateDefault().Rows;
            }

            if (Layers.Count == 0)
                Layers.Add(new KeyboardLayer { Name = "Layer 1" });

            // Ensure every base key has a unique positive stable Id
            var usedIds = new HashSet<int>();
            int nextId = 1;
            foreach (var row in Rows)
            {
                if (row == null)
                    continue;

                foreach (var key in row)
                {
                    if (key.Id > 0)
                    {
                        usedIds.Add(key.Id);
                        if (key.Id >= nextId)
                            nextId = key.Id + 1;
                    }
                }
            }

            foreach (var row in Rows)
            {
                if (row == null)
                    continue;

                foreach (var key in row)
                {
                    if (key.Id <= 0)
                    {
                        key.Id = nextId++;
                        usedIds.Add(key.Id);
                    }
                }
            }

            // Base layer never uses modifiers or overrides
            var baseLayer = Layers[0];
            baseLayer.Modifiers = LayerModifiers.None;
            baseLayer.LegacyUseCtrl = false;
            baseLayer.LegacyUseShift = false;
            baseLayer.LegacyUseAlt = false;
            baseLayer.LegacyRows = null;
            baseLayer.Overrides = new Dictionary<int, KeyOverride>();

            // Migrate legacy layers & prune stale overrides
            for (int i = 1; i < Layers.Count; i++)
            {
                var layer = Layers[i];
                layer.Overrides ??= new Dictionary<int, KeyOverride>();

                if (layer.Modifiers == LayerModifiers.None)
                {
                    LayerModifiers migrated = LayerModifiers.None;
                    if (layer.LegacyUseCtrl) migrated |= LayerModifiers.Ctrl;
                    if (layer.LegacyUseShift) migrated |= LayerModifiers.Shift;
                    if (layer.LegacyUseAlt) migrated |= LayerModifiers.Alt;
                    layer.Modifiers = migrated;
                }

                if (layer.LegacyRows != null && layer.Overrides.Count == 0)
                {
                    int rowCount = Math.Min(Rows.Count, layer.LegacyRows.Count);
                    for (int r = 0; r < rowCount; r++)
                    {
                        var baseRow = Rows[r];
                        var legacyRow = layer.LegacyRows[r];
                        int colCount = Math.Min(baseRow.Count, legacyRow.Count);
                        for (int c = 0; c < colCount; c++)
                        {
                            var baseKey = baseRow[c];
                            var legacyKey = legacyRow[c];
                            var ov = new KeyOverride();

                            if (legacyKey.Label != baseKey.Label)
                                ov.Label = legacyKey.Label;

                            if (legacyKey.IconPath != baseKey.IconPath)
                            {
                                ov.HasIconOverride = true;
                                ov.IconPath = legacyKey.IconPath;
                            }

                            if (legacyKey.VkCode != baseKey.VkCode)
                                ov.VkCode = legacyKey.VkCode;

                            if (Math.Abs(legacyKey.WidthU - baseKey.WidthU) > 1e-6)
                                ov.WidthU = legacyKey.WidthU;

                            if (!ov.IsEmpty)
                                layer.Overrides[baseKey.Id] = ov;
                        }
                    }
                }

                layer.LegacyUseCtrl = false;
                layer.LegacyUseShift = false;
                layer.LegacyUseAlt = false;
                layer.LegacyRows = null;

                // Remove stale or empty overrides
                var staleKeys = new List<int>();
                foreach (var pair in layer.Overrides)
                {
                    if (!usedIds.Contains(pair.Key) || pair.Value == null || pair.Value.IsEmpty)
                        staleKeys.Add(pair.Key);
                }
                foreach (var keyId in staleKeys)
                    layer.Overrides.Remove(keyId);
            }
        }

        public int AllocateNextKeyId()
        {
            int maxId = 0;
            foreach (var row in Rows)
            {
                foreach (var key in row)
                {
                    if (key.Id > maxId)
                        maxId = key.Id;
                }
            }
            return maxId + 1;
        }

        public static KeyboardProfile CreateDefault()
        {
            var profile = new KeyboardProfile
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
                },
                Layers = new()
                {
                    new() { Name = "Layer 1", Modifiers = LayerModifiers.None }
                }
            };

            profile.Normalize();
            return profile;
        }
    }

    internal static class IconCache
    {
        private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);

        public static ImageSource? Load(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(path);
            }
            catch
            {
                return null;
            }

            if (Cache.TryGetValue(fullPath, out var cached))
                return cached;

            if (!File.Exists(fullPath))
                return null;

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(fullPath);
                bmp.EndInit();
                bmp.Freeze();
                Cache[fullPath] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }
    }

    public class KeyViewModel : INotifyPropertyChanged
    {
        private static readonly Brush IdleBg = CreateFrozenBrush(42, 45, 52);
        private static readonly Brush SelectedBg = CreateFrozenBrush(91, 72, 34);
        private static readonly Brush PressedBg = CreateFrozenBrush(0, 168, 255);
        private static readonly Brush IdleBorder = CreateFrozenBrush(85, 90, 100);
        private static readonly Brush SelectedBorder = CreateFrozenBrush(255, 209, 102);

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private bool _isPressed;
        private bool _isSelected;
        private string _label = "";
        private string? _iconPath;
        private ImageSource? _iconImage;
        private double _effectiveWidthU;
        private int _effectiveVkCode;

        private const double KeyUnitPixels = 48.0;
        private const double KeyMarginPixels = 4.0;

        public KeyDefinition Model { get; }

        public KeyViewModel(KeyDefinition model)
        {
            Model = model;
            _label = model.Label;
            _iconPath = model.IconPath;
            _iconImage = IconCache.Load(model.IconPath);
            _effectiveWidthU = model.WidthU;
            _effectiveVkCode = model.VkCode;
        }

        public double PixelWidth => _effectiveWidthU * (KeyUnitPixels + KeyMarginPixels) - KeyMarginPixels;

        public double EffectiveWidthU => _effectiveWidthU;

        public int EffectiveVkCode => _effectiveVkCode;

        public string Label
        {
            get => _label;
            set
            {
                if (_label == value)
                    return;

                _label = value;
                OnPropertyChanged();
            }
        }

        public string? IconPath
        {
            get => _iconPath;
            set
            {
                if (_iconPath == value)
                    return;

                _iconPath = value;
                _iconImage = IconCache.Load(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(IconImage));
            }
        }

        [JsonIgnore]
        public ImageSource? IconImage => _iconImage;

        public void ApplyDisplay(string label, string? iconPath, double widthU, int vkCode)
        {
            if (_label != label)
            {
                _label = label;
                OnPropertyChanged(nameof(Label));
            }

            if (_iconPath != iconPath)
            {
                _iconPath = iconPath;
                _iconImage = IconCache.Load(iconPath);
                OnPropertyChanged(nameof(IconPath));
                OnPropertyChanged(nameof(IconImage));
            }

            if (Math.Abs(_effectiveWidthU - widthU) > 1e-6)
            {
                _effectiveWidthU = widthU;
                OnPropertyChanged(nameof(EffectiveWidthU));
                OnPropertyChanged(nameof(PixelWidth));
            }

            _effectiveVkCode = vkCode;
        }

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

        public event PropertyChangedEventHandler? PropertyChanged;
        public void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
