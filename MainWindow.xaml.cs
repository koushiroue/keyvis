using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace keyvis
{
    public partial class MainWindow : Window
    {
        private readonly GlobalKeyboardHook _hook;
        private readonly List<KeyViewModel>?[] _vkLookup = new List<KeyViewModel>?[256];
        private readonly Dictionary<int, KeyViewModel> _keyVmById = new();
        private readonly ObservableCollection<ObservableCollection<KeyViewModel>> _viewRows = new();
        private readonly ObservableCollection<KeyboardLayer> _layerItems = new();
        private readonly bool[] _pressedVks = new bool[256];
        private readonly int[] _modifierToLayer = new int[8];

        private KeyboardProfile _currentProfile;
        private KeyViewModel? _selectedKey;
        private bool _isCapturingVk;
        private bool _isUpdatingLayerControls;
        private bool _isUpdatingKeyControls;
        private int _activeLayerIndex;

        private static readonly JsonSerializerOptions SaveJsonOptions = new() { WriteIndented = true };

        // Constants for handling system menu to prevent Alt key from activating it
        private const int WM_SYSCOMMAND = 0x0112;
        private const int SC_KEYMENU = 0xF100;
        private HwndSource? _hwndSource;

        public MainWindow()
        {
            InitializeComponent();
            RowsControl.ItemsSource = _viewRows;
            LayerSelectCombo.ItemsSource = _layerItems;

            _currentProfile = KeyboardProfile.CreateDefault();
            ApplyProfile(_currentProfile, resetActiveLayer: true);

            _hook = new GlobalKeyboardHook();
            _hook.KeyStateChanged += OnKeyStateChanged;
            Closed += (_, _) =>
            {
                _hwndSource?.RemoveHook(WndProc);
                _hook.Dispose();
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            _hwndSource?.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_SYSCOMMAND && (wParam.ToInt32() & 0xFFF0) == SC_KEYMENU)
            {
                handled = true;
                return IntPtr.Zero;
            }

            return IntPtr.Zero;
        }

        private void ApplyProfile(KeyboardProfile profile, bool resetActiveLayer = false)
        {
            _selectedKey = null;
            _currentProfile = profile;
            _currentProfile.Normalize();

            if (resetActiveLayer || _activeLayerIndex >= _currentProfile.Layers.Count)
                _activeLayerIndex = 0;

            // Rebuild observable layer list only on full profile load
            _isUpdatingLayerControls = true;
            _layerItems.Clear();
            foreach (var layer in _currentProfile.Layers)
                _layerItems.Add(layer);
            _isUpdatingLayerControls = false;

            RebuildModifierMap();
            RebuildKeyViews();
            ApplyLayerOverrides(previousLayerIndex: -1, newLayerIndex: _activeLayerIndex);
            SyncLayerControls();
            ClearKeyEditorFields();
        }

        private void RebuildModifierMap()
        {
            Array.Clear(_modifierToLayer, 0, _modifierToLayer.Length);
            for (int i = 1; i < _currentProfile.Layers.Count; i++)
            {
                int mask = (int)(_currentProfile.Layers[i].Modifiers & (LayerModifiers.Ctrl | LayerModifiers.Shift | LayerModifiers.Alt));
                if (mask != 0 && _modifierToLayer[mask] == 0)
                    _modifierToLayer[mask] = i;
            }
        }

        private void RebuildKeyViews()
        {
            Array.Clear(_vkLookup, 0, _vkLookup.Length);
            _keyVmById.Clear();
            _viewRows.Clear();

            foreach (var row in _currentProfile.Rows)
            {
                var vmRow = new ObservableCollection<KeyViewModel>();
                foreach (var keyDef in row)
                {
                    var vm = new KeyViewModel(keyDef);
                    vm.IsPressed = IsVkPressed(vm.EffectiveVkCode);
                    _keyVmById[keyDef.Id] = vm;
                    RegisterVk(vm.EffectiveVkCode, vm);
                    vmRow.Add(vm);
                }
                _viewRows.Add(vmRow);
            }
        }

        private void ApplyLayerOverrides(int previousLayerIndex, int newLayerIndex)
        {
            // Revert keys overridden by the previous layer back to base values
            if (previousLayerIndex > 0 && previousLayerIndex < _currentProfile.Layers.Count)
            {
                var prevLayer = _currentProfile.Layers[previousLayerIndex];
                if (prevLayer.Overrides is { Count: > 0 })
                {
                    foreach (var keyId in prevLayer.Overrides.Keys)
                    {
                        if (!_keyVmById.TryGetValue(keyId, out var vm))
                            continue;

                        var baseModel = vm.Model;
                        UpdateVkMapping(vm, vm.EffectiveVkCode, baseModel.VkCode);
                        vm.ApplyDisplay(baseModel.Label, baseModel.IconPath, baseModel.WidthU, baseModel.VkCode);
                        vm.IsPressed = IsVkPressed(vm.EffectiveVkCode);
                    }
                }
            }

            // Apply only the sparse overrides of the new layer
            if (newLayerIndex > 0 && newLayerIndex < _currentProfile.Layers.Count)
            {
                var newLayer = _currentProfile.Layers[newLayerIndex];
                if (newLayer.Overrides is { Count: > 0 })
                {
                    foreach (var (keyId, ov) in newLayer.Overrides)
                    {
                        if (!_keyVmById.TryGetValue(keyId, out var vm))
                            continue;

                        var baseModel = vm.Model;
                        string label = ov.Label ?? baseModel.Label;
                        string? iconPath = ov.HasIconOverride ? ov.IconPath : baseModel.IconPath;
                        double widthU = ov.WidthU ?? baseModel.WidthU;
                        int vkCode = ov.VkCode ?? baseModel.VkCode;

                        UpdateVkMapping(vm, vm.EffectiveVkCode, vkCode);
                        vm.ApplyDisplay(label, iconPath, widthU, vkCode);
                        vm.IsPressed = IsVkPressed(vm.EffectiveVkCode);
                    }
                }
            }
        }

        private bool IsVkPressed(int vkCode) => (uint)vkCode < 256 && _pressedVks[vkCode];

        private void RegisterVk(int vkCode, KeyViewModel vm)
        {
            if ((uint)vkCode >= 256)
                return;

            var list = _vkLookup[vkCode];
            if (list == null)
            {
                list = new List<KeyViewModel>(2);
                _vkLookup[vkCode] = list;
            }
            if (!list.Contains(vm))
                list.Add(vm);
        }

        private void UnregisterVk(int vkCode, KeyViewModel vm)
        {
            if ((uint)vkCode >= 256)
                return;

            var list = _vkLookup[vkCode];
            list?.Remove(vm);
        }

        private void UpdateVkMapping(KeyViewModel vm, int oldVk, int newVk)
        {
            if (oldVk == newVk)
                return;

            UnregisterVk(oldVk, vm);
            RegisterVk(newVk, vm);
        }

        private void SyncLayerControls()
        {
            if (_currentProfile.Layers.Count == 0)
                return;

            _activeLayerIndex = Math.Clamp(_activeLayerIndex, 0, _currentProfile.Layers.Count - 1);
            var layer = _currentProfile.Layers[_activeLayerIndex];

            _isUpdatingLayerControls = true;
            if (!ReferenceEquals(LayerSelectCombo.SelectedItem, layer))
                LayerSelectCombo.SelectedItem = layer;
            if (LayerNameBox.Text != layer.Name)
                LayerNameBox.Text = layer.Name;

            bool canToggle = _activeLayerIndex > 0;
            LayerCtrlCheck.IsEnabled = canToggle;
            LayerShiftCheck.IsEnabled = canToggle;
            LayerAltCheck.IsEnabled = canToggle;
            LayerCtrlCheck.IsChecked = layer.Modifiers.HasFlag(LayerModifiers.Ctrl);
            LayerShiftCheck.IsChecked = layer.Modifiers.HasFlag(LayerModifiers.Shift);
            LayerAltCheck.IsChecked = layer.Modifiers.HasFlag(LayerModifiers.Alt);
            RemoveLayerBtn.IsEnabled = canToggle;
            _isUpdatingLayerControls = false;
        }

        private void SyncKeyEditorFields(KeyViewModel vm)
        {
            _isUpdatingKeyControls = true;
            EditLabelBox.Text = vm.Label;
            EditWidthBox.Text = vm.EffectiveWidthU.ToString("0.###");
            EditVkBox.Text = vm.EffectiveVkCode.ToString("X2");
            EditSpacerCheck.IsChecked = string.IsNullOrEmpty(vm.Label);
            _isUpdatingKeyControls = false;
        }

        private void ClearKeyEditorFields()
        {
            _isUpdatingKeyControls = true;
            EditLabelBox.Clear();
            EditWidthBox.Clear();
            EditVkBox.Clear();
            EditSpacerCheck.IsChecked = false;
            _isUpdatingKeyControls = false;
        }

        private void ActivateLayer(int layerIndex, bool syncKeyFields = false)
        {
            if (layerIndex < 0 || layerIndex >= _currentProfile.Layers.Count || layerIndex == _activeLayerIndex)
                return;

            int previousIndex = _activeLayerIndex;
            _activeLayerIndex = layerIndex;
            ApplyLayerOverrides(previousIndex, layerIndex);

            if (EditorPanel.Visibility == Visibility.Visible)
            {
                SyncLayerControls();
                if (syncKeyFields && _selectedKey != null)
                    SyncKeyEditorFields(_selectedKey);
            }
        }

        private int FindLayerForCurrentModifiers()
        {
            int mask = 0;
            if (_pressedVks[0x11] || _pressedVks[0xA2] || _pressedVks[0xA3])
                mask |= (int)LayerModifiers.Ctrl;
            if (_pressedVks[0x10] || _pressedVks[0xA0] || _pressedVks[0xA1])
                mask |= (int)LayerModifiers.Shift;
            if (_pressedVks[0x12] || _pressedVks[0xA4] || _pressedVks[0xA5])
                mask |= (int)LayerModifiers.Alt;

            return _modifierToLayer[mask];
        }

        private void OnKeyStateChanged(int vkCode, bool isPressed)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => OnKeyStateChanged(vkCode, isPressed)));
                return;
            }

            if ((uint)vkCode >= 256)
                return;

            if (_isCapturingVk && isPressed && _selectedKey != null)
            {
                _isCapturingVk = false;
                CaptureVkBtn.Content = "Capture Key";
                SetKeyVk(_selectedKey, vkCode);
                _isUpdatingKeyControls = true;
                EditVkBox.Text = vkCode.ToString("X2");
                _isUpdatingKeyControls = false;
                StatusHint.Text = $"Captured VK: 0x{vkCode:X2}";
            }

            _pressedVks[vkCode] = isPressed;

            bool isModifier = vkCode is 0x10 or 0x11 or 0x12 or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;
            if (isModifier && EditModeCheck.IsChecked != true)
            {
                int targetLayer = FindLayerForCurrentModifiers();
                if (targetLayer != _activeLayerIndex)
                    ActivateLayer(targetLayer);
            }

            var keys = _vkLookup[vkCode];
            if (keys != null)
            {
                for (int i = 0; i < keys.Count; i++)
                    keys[i].IsPressed = isPressed;
            }
        }

        private KeyOverride GetOrCreateOverride(KeyViewModel vm)
        {
            var layer = _currentProfile.Layers[_activeLayerIndex];
            if (!layer.Overrides.TryGetValue(vm.Model.Id, out var ov))
            {
                ov = new KeyOverride();
                layer.Overrides[vm.Model.Id] = ov;
            }
            return ov;
        }

        private void CleanupOverrideIfEmpty(KeyViewModel vm)
        {
            var layer = _currentProfile.Layers[_activeLayerIndex];
            if (layer.Overrides.TryGetValue(vm.Model.Id, out var ov) && ov.IsEmpty)
                layer.Overrides.Remove(vm.Model.Id);
        }

        private void SetKeyLabel(KeyViewModel vm, string label)
        {
            if (_activeLayerIndex == 0)
            {
                vm.Model.Label = label;
            }
            else
            {
                if (label == vm.Model.Label)
                {
                    if (_currentProfile.Layers[_activeLayerIndex].Overrides.TryGetValue(vm.Model.Id, out var ov))
                    {
                        ov.Label = null;
                        CleanupOverrideIfEmpty(vm);
                    }
                }
                else
                {
                    GetOrCreateOverride(vm).Label = label;
                }
            }

            vm.Label = label;
        }

        private void SetKeyIcon(KeyViewModel vm, string? iconPath)
        {
            if (_activeLayerIndex == 0)
            {
                vm.Model.IconPath = iconPath;
            }
            else
            {
                if (iconPath == vm.Model.IconPath)
                {
                    if (_currentProfile.Layers[_activeLayerIndex].Overrides.TryGetValue(vm.Model.Id, out var ov))
                    {
                        ov.HasIconOverride = false;
                        ov.IconPath = null;
                        CleanupOverrideIfEmpty(vm);
                    }
                }
                else
                {
                    var ov = GetOrCreateOverride(vm);
                    ov.HasIconOverride = true;
                    ov.IconPath = iconPath;
                }
            }

            vm.IconPath = iconPath;
        }

        private void SetKeyWidth(KeyViewModel vm, double widthU)
        {
            double clamped = Math.Max(0.25, widthU);
            if (_activeLayerIndex == 0)
            {
                vm.Model.WidthU = clamped;
            }
            else
            {
                if (Math.Abs(clamped - vm.Model.WidthU) <= 1e-6)
                {
                    if (_currentProfile.Layers[_activeLayerIndex].Overrides.TryGetValue(vm.Model.Id, out var ov))
                    {
                        ov.WidthU = null;
                        CleanupOverrideIfEmpty(vm);
                    }
                }
                else
                {
                    GetOrCreateOverride(vm).WidthU = clamped;
                }
            }

            vm.ApplyDisplay(vm.Label, vm.IconPath, clamped, vm.EffectiveVkCode);
        }

        private void SetKeyVk(KeyViewModel vm, int vkCode)
        {
            int previousVk = vm.EffectiveVkCode;
            if (_activeLayerIndex == 0)
            {
                vm.Model.VkCode = vkCode;
            }
            else
            {
                if (vkCode == vm.Model.VkCode)
                {
                    if (_currentProfile.Layers[_activeLayerIndex].Overrides.TryGetValue(vm.Model.Id, out var ov))
                    {
                        ov.VkCode = null;
                        CleanupOverrideIfEmpty(vm);
                    }
                }
                else
                {
                    GetOrCreateOverride(vm).VkCode = vkCode;
                }
            }

            UpdateVkMapping(vm, previousVk, vkCode);
            vm.ApplyDisplay(vm.Label, vm.IconPath, vm.EffectiveWidthU, vkCode);
            vm.IsPressed = IsVkPressed(vkCode);
        }

        private void Key_LeftClick(object sender, MouseButtonEventArgs e)
        {
            if (EditModeCheck.IsChecked != true || sender is not FrameworkElement { DataContext: KeyViewModel vm })
                return;

            SelectKey(vm);
            SyncKeyEditorFields(vm);
            StatusHint.Text = $"Selected {vm.Label} (VK: 0x{vm.EffectiveVkCode:X2})";
            e.Handled = true;
        }

        private void Key_RightClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: KeyViewModel vm })
            {
                SelectKey(vm);
                SyncKeyEditorFields(vm);
                ShowKeyEditorDialog(vm);
            }
        }

        private void ShowKeyEditorDialog(KeyViewModel vm)
        {
            var dlg = new Window
            {
                Title = $"Customize Key (VK: 0x{vm.EffectiveVkCode:X2})",
                Width = 340,
                Height = 190,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = Background,
                Foreground = Foreground
            };

            var root = new StackPanel { Margin = new Thickness(14) };
            root.Children.Add(new TextBlock { Text = "Key Label Text (or Unicode icon glyph):" });

            var textBox = new TextBox { Text = vm.Label, Margin = new Thickness(0, 4, 0, 10), Padding = new Thickness(4) };
            root.Children.Add(textBox);

            var iconRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var browseBtn = new Button { Content = "Choose Icon (.png/.ico)...", Padding = new Thickness(8, 3, 8, 3) };
            var clearBtn = new Button { Content = "Clear Icon", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0) };
            string? selectedIcon = vm.IconPath;

            browseBtn.Click += (_, _) =>
            {
                var ofd = new OpenFileDialog { Filter = "Image Files|*.png;*.ico;*.jpg;*.bmp" };
                if (ofd.ShowDialog() == true) selectedIcon = ofd.FileName;
            };
            clearBtn.Click += (_, _) => selectedIcon = null;

            iconRow.Children.Add(browseBtn);
            iconRow.Children.Add(clearBtn);
            root.Children.Add(iconRow);

            var okBtn = new Button { Content = "Apply", Width = 80, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(6, 4, 6, 4) };
            okBtn.Click += (_, _) =>
            {
                SetKeyLabel(vm, textBox.Text);
                SetKeyIcon(vm, selectedIcon);
                SyncKeyEditorFields(vm);
                dlg.Close();
            };
            root.Children.Add(okBtn);

            dlg.Content = root;
            dlg.ShowDialog();
        }

        private void SaveProfile_Click(object sender, RoutedEventArgs e)
        {
            var sfd = new SaveFileDialog { Filter = "JSON Profile|*.json", FileName = "my-keyboard-profile.json" };
            if (sfd.ShowDialog() == true)
            {
                string json = JsonSerializer.Serialize(_currentProfile, SaveJsonOptions);
                File.WriteAllText(sfd.FileName, json);
            }
        }

        private void LoadProfile_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog { Filter = "JSON Profile|*.json" };
            if (ofd.ShowDialog() == true)
            {
                string json = File.ReadAllText(ofd.FileName);
                var loaded = JsonSerializer.Deserialize<KeyboardProfile>(json);
                if (loaded != null) ApplyProfile(loaded, resetActiveLayer: true);
            }
        }

        private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void KeyboardLayout_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (EditModeCheck.IsChecked != true && e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void MenuBtn_Click(object sender, RoutedEventArgs e)
        {
            MenuBtn.ContextMenu.PlacementTarget = MenuBtn;
            MenuBtn.ContextMenu.IsOpen = true;
        }

        private void SetDefault_Click(object sender, RoutedEventArgs e)
        {
            var json = JsonSerializer.Serialize(_currentProfile, SaveJsonOptions);
            File.WriteAllText("default-profile.json", json);
        }

        private void ResetDefault_Click(object sender, RoutedEventArgs e)
        {
            ApplyProfile(KeyboardProfile.CreateDefault(), resetActiveLayer: true);
            if (File.Exists("default-profile.json"))
                File.Delete("default-profile.json");
        }

        private void EditMode_Changed(object sender, RoutedEventArgs e)
        {
            bool editing = EditModeCheck.IsChecked == true;
            if (_selectedKey != null)
                _selectedKey.IsSelected = editing;
            EditorPanel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            if (editing)
            {
                SyncLayerControls();
                if (_selectedKey != null)
                    SyncKeyEditorFields(_selectedKey);
                StatusHint.Text = "Click a key to select it for editing";
            }
            else
            {
                _isCapturingVk = false;
                CaptureVkBtn.Content = "Capture Key";
                ActivateLayer(FindLayerForCurrentModifiers());
                StatusHint.Text = "Press any keys to visualize";
            }
        }

        private void SelectKey(KeyViewModel vm)
        {
            if (_selectedKey != null)
                _selectedKey.IsSelected = false;

            _selectedKey = vm;
            vm.IsSelected = EditModeCheck.IsChecked == true;
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void EditLabelBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUpdatingKeyControls && _selectedKey != null)
            {
                SetKeyLabel(_selectedKey, EditLabelBox.Text);
                _isUpdatingKeyControls = true;
                EditSpacerCheck.IsChecked = string.IsNullOrEmpty(EditLabelBox.Text);
                _isUpdatingKeyControls = false;
            }
        }

        private void WidthMinus_Click(object sender, RoutedEventArgs e) => ChangeSelectedWidth(-0.25);
        private void WidthPlus_Click(object sender, RoutedEventArgs e) => ChangeSelectedWidth(0.25);

        private void ChangeSelectedWidth(double delta)
        {
            if (_selectedKey == null)
                return;

            SetKeyWidth(_selectedKey, _selectedKey.EffectiveWidthU + delta);
            _isUpdatingKeyControls = true;
            EditWidthBox.Text = _selectedKey.EffectiveWidthU.ToString("0.###");
            _isUpdatingKeyControls = false;
        }

        private void EditWidthBox_Commit(object sender, RoutedEventArgs e) => CommitWidth();

        private void EditWidthBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitWidth();
                EditWidthBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }
        }

        private void CommitWidth()
        {
            if (!_isUpdatingKeyControls && _selectedKey != null && double.TryParse(EditWidthBox.Text, out var width))
            {
                SetKeyWidth(_selectedKey, width);
                _isUpdatingKeyControls = true;
                EditWidthBox.Text = _selectedKey.EffectiveWidthU.ToString("0.###");
                _isUpdatingKeyControls = false;
            }
        }

        private void EditVkBox_Commit(object sender, RoutedEventArgs e) => CommitVk();

        private void EditVkBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitVk();
                EditVkBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }
        }

        private void CommitVk()
        {
            if (!_isUpdatingKeyControls && _selectedKey != null &&
                int.TryParse(EditVkBox.Text, System.Globalization.NumberStyles.HexNumber, null, out var vk) &&
                (uint)vk < 256)
            {
                SetKeyVk(_selectedKey, vk);
            }
        }

        private void CaptureVkBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_isCapturingVk)
            {
                _isCapturingVk = false;
                CaptureVkBtn.Content = "Capture Key";
                StatusHint.Text = "Key capture cancelled";
                return;
            }

            if (_selectedKey == null)
            {
                StatusHint.Text = "Select a key before capturing a keycode";
                return;
            }

            _isCapturingVk = true;
            CaptureVkBtn.Content = "Press a key...";
            StatusHint.Text = "Press the key to assign to the selected key";
        }

        private void EditSpacer_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isUpdatingKeyControls && _selectedKey != null && EditSpacerCheck.IsChecked == true)
            {
                SetKeyLabel(_selectedKey, "");
                _isUpdatingKeyControls = true;
                EditLabelBox.Text = "";
                _isUpdatingKeyControls = false;
            }
        }

        private void ChooseIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null)
                return;

            var ofd = new OpenFileDialog { Filter = "Image Files|*.png;*.ico;*.jpg;*.bmp" };
            if (ofd.ShowDialog() == true)
                SetKeyIcon(_selectedKey, ofd.FileName);
        }

        private void ClearIcon_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey != null)
                SetKeyIcon(_selectedKey, null);
        }

        private void MoveKeyLeft_Click(object sender, RoutedEventArgs e) => MoveSelectedKey(-1);
        private void MoveKeyRight_Click(object sender, RoutedEventArgs e) => MoveSelectedKey(1);

        private void MoveSelectedKey(int offset)
        {
            if (_selectedKey == null)
                return;

            for (int r = 0; r < _currentProfile.Rows.Count; r++)
            {
                var modelRow = _currentProfile.Rows[r];
                var index = modelRow.IndexOf(_selectedKey.Model);
                if (index < 0)
                    continue;

                var target = index + offset;
                if (target >= 0 && target < modelRow.Count)
                {
                    modelRow.RemoveAt(index);
                    modelRow.Insert(target, _selectedKey.Model);
                    _viewRows[r].Move(index, target);
                }
                break;
            }
        }

        private void AddKey_Click(object sender, RoutedEventArgs e)
        {
            int rowIndex = -1;
            if (_selectedKey != null)
            {
                for (int r = 0; r < _currentProfile.Rows.Count; r++)
                {
                    if (_currentProfile.Rows[r].Contains(_selectedKey.Model))
                    {
                        rowIndex = r;
                        break;
                    }
                }
            }

            if (rowIndex < 0 && _currentProfile.Rows.Count > 0)
                rowIndex = 0;
            if (rowIndex < 0)
                return;

            var keyDef = new KeyDefinition
            {
                Id = _currentProfile.AllocateNextKeyId(),
                Label = "Key",
                VkCode = 0,
                WidthU = 1.0
            };

            _currentProfile.Rows[rowIndex].Add(keyDef);
            var vm = new KeyViewModel(keyDef);
            _keyVmById[keyDef.Id] = vm;
            RegisterVk(keyDef.VkCode, vm);
            _viewRows[rowIndex].Add(vm);
        }

        private void DeleteKey_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null)
                return;

            var keyToDelete = _selectedKey;
            for (int r = 0; r < _currentProfile.Rows.Count; r++)
            {
                int index = _currentProfile.Rows[r].IndexOf(keyToDelete.Model);
                if (index >= 0)
                {
                    _currentProfile.Rows[r].RemoveAt(index);
                    _viewRows[r].RemoveAt(index);
                    UnregisterVk(keyToDelete.EffectiveVkCode, keyToDelete);
                    _keyVmById.Remove(keyToDelete.Model.Id);

                    for (int i = 1; i < _currentProfile.Layers.Count; i++)
                        _currentProfile.Layers[i].Overrides.Remove(keyToDelete.Model.Id);

                    _selectedKey = null;
                    ClearKeyEditorFields();
                    break;
                }
            }
        }

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            _currentProfile.Rows.Add(new List<KeyDefinition>());
            _viewRows.Add(new ObservableCollection<KeyViewModel>());
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedKey == null)
                return;

            for (int r = 0; r < _currentProfile.Rows.Count; r++)
            {
                if (!_currentProfile.Rows[r].Contains(_selectedKey.Model))
                    continue;

                foreach (var key in _currentProfile.Rows[r])
                {
                    if (_keyVmById.TryGetValue(key.Id, out var vm))
                    {
                        UnregisterVk(vm.EffectiveVkCode, vm);
                        _keyVmById.Remove(key.Id);
                    }
                    for (int i = 1; i < _currentProfile.Layers.Count; i++)
                        _currentProfile.Layers[i].Overrides.Remove(key.Id);
                }

                _currentProfile.Rows.RemoveAt(r);
                _viewRows.RemoveAt(r);
                _selectedKey = null;
                ClearKeyEditorFields();
                break;
            }
        }

        private void TopMost_Changed(object sender, RoutedEventArgs e) =>
            Topmost = TopMostMenuItem.IsChecked;

        private void LayerSelectCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isUpdatingLayerControls && LayerSelectCombo.SelectedItem is KeyboardLayer layer)
            {
                int idx = _currentProfile.Layers.IndexOf(layer);
                if (idx >= 0)
                    ActivateLayer(idx, syncKeyFields: true);
            }
        }

        private void LayerNameBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUpdatingLayerControls &&
                _activeLayerIndex >= 0 &&
                _activeLayerIndex < _currentProfile.Layers.Count &&
                !string.IsNullOrWhiteSpace(LayerNameBox.Text))
            {
                _currentProfile.Layers[_activeLayerIndex].Name = LayerNameBox.Text.Trim();
            }
        }

        private void LayerNameBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_activeLayerIndex >= 0 &&
                _activeLayerIndex < _currentProfile.Layers.Count &&
                string.IsNullOrWhiteSpace(LayerNameBox.Text))
            {
                _isUpdatingLayerControls = true;
                LayerNameBox.Text = _currentProfile.Layers[_activeLayerIndex].Name;
                _isUpdatingLayerControls = false;
            }
        }

        private void AddLayer_Click(object sender, RoutedEventArgs e)
        {
            int suffix = 1;
            string name;
            do
            {
                name = $"Layer {++suffix}";
            } while (_currentProfile.Layers.Any(layer => string.Equals(layer.Name, name, StringComparison.OrdinalIgnoreCase)));

            var layer = new KeyboardLayer
            {
                Name = name,
                Modifiers = LayerModifiers.None,
                Overrides = new Dictionary<int, KeyOverride>()
            };

            _currentProfile.Layers.Add(layer);
            _layerItems.Add(layer);
            RebuildModifierMap();
            ActivateLayer(_currentProfile.Layers.Count - 1, syncKeyFields: true);
            StatusHint.Text = $"Added {name} (inherits base layout; edit any key to override)";
        }

        private void RemoveLayer_Click(object sender, RoutedEventArgs e)
        {
            if (_activeLayerIndex <= 0 || _activeLayerIndex >= _currentProfile.Layers.Count)
                return;

            int removeIndex = _activeLayerIndex;
            int targetIndex = Math.Min(removeIndex, _currentProfile.Layers.Count - 2);

            // Revert removed layer overrides to base, remove it, then apply new target layer overrides
            ApplyLayerOverrides(removeIndex, newLayerIndex: 0);
            _currentProfile.Layers.RemoveAt(removeIndex);
            _isUpdatingLayerControls = true;
            _layerItems.RemoveAt(removeIndex);
            _isUpdatingLayerControls = false;

            _activeLayerIndex = targetIndex;
            ApplyLayerOverrides(previousLayerIndex: -1, newLayerIndex: _activeLayerIndex);
            RebuildModifierMap();
            SyncLayerControls();
            if (_selectedKey != null)
                SyncKeyEditorFields(_selectedKey);
        }

        private void LayerModifier_Changed(object sender, RoutedEventArgs e)
        {
            if (_isUpdatingLayerControls || _activeLayerIndex <= 0 || _activeLayerIndex >= _currentProfile.Layers.Count)
                return;

            var layer = _currentProfile.Layers[_activeLayerIndex];
            LayerModifiers mods = LayerModifiers.None;
            if (LayerCtrlCheck.IsChecked == true) mods |= LayerModifiers.Ctrl;
            if (LayerShiftCheck.IsChecked == true) mods |= LayerModifiers.Shift;
            if (LayerAltCheck.IsChecked == true) mods |= LayerModifiers.Alt;

            if (mods != LayerModifiers.None)
            {
                for (int i = 1; i < _currentProfile.Layers.Count; i++)
                {
                    if (i != _activeLayerIndex && _currentProfile.Layers[i].Modifiers == mods)
                    {
                        StatusHint.Text = "Another layer already uses that modifier combination";
                        SyncLayerControls();
                        return;
                    }
                }
            }
            layer.Modifiers = mods;
            RebuildModifierMap();
        }
    }
}