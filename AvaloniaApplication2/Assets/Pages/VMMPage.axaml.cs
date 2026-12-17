using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using System;

namespace AvaloniaApplication2.Assets.Pages
{
    public partial class VMMPage : UserControl
    {
        public event Action<string, string>? SaveRequested;
        public event Action? CancelRequested;

        private readonly TextBox[] _boxes;
        private readonly string[] _boxLabels = { "MACHINE ID", "MACHINE NAME" };
        private int _activeBoxIndex = 0;
        private bool _isNumericMode = false;
        private bool _isCaps = true;
        private readonly Button[] _letterButtons;

        private static readonly IBrush LimeBrush = Brush.Parse("#A3FF00");
        private static readonly IBrush WhiteBrush = Brush.Parse("#FFFFFF");

        public VMMPage()
        {
            InitializeComponent();

            _boxes = new[] { MachineIdTextBox, MachineNameTextBox };

            _letterButtons = new[]
            {
                KeyQ, KeyW, KeyE, KeyR, KeyT, KeyY, KeyU, KeyI, KeyO, KeyP,
                KeyA, KeyS, KeyD, KeyF, KeyG, KeyH, KeyJ, KeyK, KeyL,
                KeyZ, KeyX, KeyC, KeyV, KeyB, KeyN, KeyM
            };

            for (int i = 0; i < _boxes.Length; i++)
            {
                int captured = i;
                _boxes[i].AddHandler(InputElement.PointerPressedEvent, (_, _) => SelectActiveField(captured),
                    RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
                _boxes[i].GotFocus += (_, _) => SelectActiveField(captured);
            }

            SaveButton.Click += (_, _) =>
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
                string machineId = MachineIdTextBox.Text?.Trim() ?? "";
                string machineName = MachineNameTextBox.Text?.Trim() ?? "";

                SaveRequested?.Invoke(machineId, machineName);
            };

            CancelButton.Click += (_, _) =>
            {
                if (KeypadBorder != null) KeypadBorder.IsVisible = false;
                if (KeypadUnhideButton != null) KeypadUnhideButton.IsVisible = false;
                CancelRequested?.Invoke();
            };
        }

        public void SetValues(string machineId, string machineName)
        {
            MachineIdTextBox.Text = machineId;
            MachineNameTextBox.Text = machineName;
        }

        private void SelectActiveField(int index)
        {
            _activeBoxIndex = Math.Clamp(index, 0, _boxes.Length - 1);
            if (ActiveFieldLabel != null)
            {
                ActiveFieldLabel.Text = _boxLabels[_activeBoxIndex];
            }
            if (KeypadBorder != null)
            {
                KeypadBorder.IsVisible = true;
            }
            if (KeypadUnhideButton != null)
            {
                KeypadUnhideButton.IsVisible = false;
            }
            _boxes[_activeBoxIndex].Focus();
        }

        private void KeypadHide_Click(object? sender, RoutedEventArgs e)
        {
            if (KeypadBorder != null)
            {
                KeypadBorder.IsVisible = false;
            }
            if (KeypadUnhideButton != null)
            {
                KeypadUnhideButton.IsVisible = true;
            }
        }

        private void KeypadUnhide_Click(object? sender, RoutedEventArgs e)
        {
            if (KeypadBorder != null)
            {
                KeypadBorder.IsVisible = true;
            }
            if (KeypadUnhideButton != null)
            {
                KeypadUnhideButton.IsVisible = false;
            }
        }

        private void PrevField_Click(object? sender, RoutedEventArgs e)
        {
            int prev = _activeBoxIndex - 1;
            if (prev < 0) prev = _boxes.Length - 1;
            SelectActiveField(prev);
        }

        private void NextField_Click(object? sender, RoutedEventArgs e)
        {
            int next = (_activeBoxIndex + 1) % _boxes.Length;
            SelectActiveField(next);
        }

        private void SetKeypadMode(bool numeric)
        {
            _isNumericMode = numeric;
            if (NumericKeypadGrid != null) NumericKeypadGrid.IsVisible = numeric;
            if (QwertyKeypadGrid != null) QwertyKeypadGrid.IsVisible = !numeric;
            if (KeypadModeButton != null) KeypadModeButton.Content = numeric ? "ABC" : "123";
        }

        private void KeypadMode_Click(object? sender, RoutedEventArgs e)
        {
            SetKeypadMode(!_isNumericMode);
        }

        private void KeypadCaps_Click(object? sender, RoutedEventArgs e)
        {
            _isCaps = !_isCaps;
            UpdateCapsState();
        }

        private void UpdateCapsState()
        {
            if (CapsButton != null)
            {
                CapsButton.Content = _isCaps ? "CAPS" : "caps";
                CapsButton.Foreground = _isCaps ? LimeBrush : WhiteBrush;
            }

            foreach (Button btn in _letterButtons)
            {
                if (btn.Tag is string s && !string.IsNullOrEmpty(s))
                {
                    btn.Content = _isCaps ? s.ToUpperInvariant() : s.ToLowerInvariant();
                }
            }
        }

        private void InsertText(string text)
        {
            TextBox active = _boxes[_activeBoxIndex];
            string current = active.Text ?? "";
            int start = Math.Clamp(active.SelectionStart, 0, current.Length);
            int end = Math.Clamp(active.SelectionEnd, 0, current.Length);
            if (start > end) { int t = start; start = end; end = t; }

            int len = end - start;
            if (len > 0)
            {
                active.Text = current.Remove(start, len).Insert(start, text);
                active.CaretIndex = start + text.Length;
                active.SelectionStart = active.CaretIndex;
                active.SelectionEnd = active.CaretIndex;
            }
            else
            {
                int caret = Math.Clamp(active.CaretIndex, 0, current.Length);
                active.Text = current.Insert(caret, text);
                active.CaretIndex = caret + text.Length;
            }
        }

        private void DeleteText()
        {
            TextBox active = _boxes[_activeBoxIndex];
            string current = active.Text ?? "";
            if (current.Length == 0) return;

            int start = Math.Clamp(active.SelectionStart, 0, current.Length);
            int end = Math.Clamp(active.SelectionEnd, 0, current.Length);
            if (start > end) { int t = start; start = end; end = t; }

            int len = end - start;
            if (len > 0)
            {
                active.Text = current.Remove(start, len);
                active.CaretIndex = start;
                active.SelectionStart = start;
                active.SelectionEnd = start;
            }
            else
            {
                int caret = Math.Clamp(active.CaretIndex, 0, current.Length);
                if (caret > 0)
                {
                    active.Text = current.Remove(caret - 1, 1);
                    active.CaretIndex = caret - 1;
                }
            }
        }

        private void ClearText()
        {
            _boxes[_activeBoxIndex].Text = "";
            _boxes[_activeBoxIndex].CaretIndex = 0;
        }

        private void KeypadDigit_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            string digit = (btn.Tag as string) ?? (btn.Content?.ToString() ?? "");
            if (string.IsNullOrEmpty(digit)) return;
            InsertText(digit);
        }

        private void KeypadBackspace_Click(object? sender, RoutedEventArgs e)
        {
            DeleteText();
        }

        private void KeypadClear_Click(object? sender, RoutedEventArgs e)
        {
            ClearText();
        }

        private void QwertyKey_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button btn) return;
            string text = btn.Content?.ToString() ?? "";
            if (string.IsNullOrEmpty(text)) return;
            InsertText(text);
        }

        private void KeypadSpace_Click(object? sender, RoutedEventArgs e)
        {
            InsertText(" ");
        }
    }
}
