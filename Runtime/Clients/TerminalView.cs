using System;
using System.Collections.Generic;
using System.Text;
using Nox.CCK.Utils;
using Nox.Terminal.Emulation;
using Nox.Terminal.Runtime;
using Nox.UI.Keyboards;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Nox.Terminal.Clients {
	/// <summary>
	/// Draws a <see cref="TerminalEmulator"/> on a single TMP label: the grid is sized from the rect the view
	/// fills (columns x rows, no scrolling), and the keyboard of the machine is read as a terminal does, so
	/// the prompt of the shell takes everything that is typed without any field of the page.
	/// </summary>
	[DisallowMultipleComponent]
	internal sealed class TerminalView : MonoBehaviour, IKeyboardTarget, IKeyboardSuggestions {
		private const float BlinkDelay = 0.5f;
		private const float RepeatDelay = 0.45f;
		private const float RepeatRate = 0.05f;
		private const float DefaultFontSize = 20f;

		/// <summary>Only one view of the menus takes the keyboard, the last one shown.</summary>
		private static TerminalView _active;

		/// <summary>Characters received from the text input of the system, to fall back on the keys only when it is silent.</summary>
		private static int _textStamp;

		public TerminalEmulator Emulator;
		public TerminalShell Shell;
		public float FontSize = DefaultFontSize;

		/// <summary>The keys typed on the machine go into this terminal.</summary>
		public bool Focused
			=> _active == this && Emulator != null && Shell != null && !_lostFocus && !FieldFocused();

		private TextMeshProUGUI _label;
		private RectTransform _rect;
		private readonly StringBuilder _builder = new(8192);

		private Vector2 _size;
		private float _lineHeight;
		private int _version = -1;
		private bool _cursorShown = true;
		private float _blinkAt;
		private bool _lostFocus;
		private bool _focused;
		private bool _windowPressed;
		private int _pressFrame = -1;
		private float _dragPixels;

		private int _textSeen;
		private Key _repeatKey = Key.None;
		private float _repeatNext;

		private void Awake() {
			_rect  = (RectTransform)transform;
			_label = gameObject.GetOrAddComponent<TextMeshProUGUI>();

			_label.richText          = true;
			_label.alignment         = TextAlignmentOptions.TopLeft;
			_label.textWrappingMode  = TextWrappingModes.NoWrap;
			_label.overflowMode      = TextOverflowModes.Overflow;
			_label.raycastTarget     = false;
			_label.color             = Color.white;
			_label.margin            = Vector4.zero;
			_label.lineSpacing       = 0f;
		}

		private void OnEnable() {
			_active = this;

			if (Keyboard.current != null)
				Keyboard.current.onTextInput += OnText;
		}

		private void OnDisable() {
			if (Keyboard.current != null)
				Keyboard.current.onTextInput -= OnText;

			if (_active == this)
				_active = null;

			SuppressNavigation(false);
		}

		private void Update() {
			if (Emulator == null)
				return;

			var size = _rect.rect.size;

			if (size != _size)
				ApplySize(size);

			UpdateFocus();

			if (Shell != null && _size != Vector2.zero) {
				Shell.Start();
				HandleKeys();
			}

			if (Emulator.Version != _version) {
				_blinkAt      = Time.unscaledTime + BlinkDelay;
				_cursorShown  = true;
				Render();
			} else if (Time.unscaledTime >= _blinkAt) {
				_blinkAt     = Time.unscaledTime + BlinkDelay;
				_cursorShown = !_cursorShown;
				Render();
			}
		}

		#region Layout

		/// <summary>
		/// Sizes the grid from the rect: the advance of a cell is fixed by the monospaced tag, the height of a
		/// line by the metrics of the font, and the columns and rows follow from what the console can hold.
		/// </summary>
		private void ApplySize(Vector2 size) {
			var first = _size == Vector2.zero;

			_size = size;

			var face  = _label.font ? _label.font.faceInfo : default;
			var scale = face.pointSize > 0f ? FontSize / face.pointSize : 1f;

			_lineHeight = Mathf.Max(1f, face.lineHeight * scale);
			_label.fontSize = FontSize;

			var columns = Mathf.Max(8, Mathf.FloorToInt(size.x / (FontSize * TerminalRenderer.CELL_ADVANCE)));
			var rows    = Mathf.Max(3, Mathf.FloorToInt(size.y / _lineHeight));

			var resized = Emulator.Buffer.Columns != columns || Emulator.Buffer.Rows != rows;

			Emulator.Resize(columns, rows);

			if (resized && !first)
				Shell?.OnResize();

			_version = -1;
		}

		private void Render() {
			TerminalRenderer.Build(Emulator, CursorVisible, _builder);

			var value = _builder.ToString();

			if (_label.text != value)
				_label.text = value;

			_version = Emulator.Version;
		}

		private bool CursorVisible
			=> Shell != null && Shell.Editing && _cursorShown && Focused && Emulator.Buffer.ScrollOffset == 0;

		#endregion

		#region Focus

		/// <summary>The window of the terminal was pressed: it takes the keyboard back.</summary>
		public void TakeFocus() {
			_lostFocus     = false;
			_windowPressed = true;
			_cursorShown   = true;
			_blinkAt       = Time.unscaledTime + BlinkDelay;
			_version       = -1;

			var system = EventSystem.current;

			if (system && system.currentSelectedGameObject != gameObject)
				system.SetSelectedGameObject(gameObject);
		}

		#region On-screen keyboard

		GameObject IKeyboardTarget.Host
			=> gameObject;

		bool IKeyboardTarget.IsUsable
			=> isActiveAndEnabled && Shell != null && Shell.Editing;

		bool IKeyboardTarget.IsFocused
			=> Focused;

		bool IKeyboardTarget.IsMultiline
			=> false;

		KeyboardInputMode IKeyboardTarget.Mode
			=> KeyboardInputMode.Text;

		string IKeyboardTarget.Text {
			get => Shell != null ? Shell.Line : string.Empty;
			set {
				if (Shell == null)
					return;

				Shell.SetLine(value);
				_version = -1;
			}
		}

		int IKeyboardTarget.Caret {
			get => Shell != null ? Shell.Caret : 0;
			set {
				if (Shell == null)
					return;

				var delta = value - Shell.Caret;

				if (delta != 0)
					Shell.MoveCaret(delta);

				_version = -1;
			}
		}

		void IKeyboardTarget.Refresh()
			=> _version = -1;

		/// <summary>
		/// Return of the keyboard: it runs the line, exactly as the return of the machine keyboard does, and the
		/// keys stay up so the next command can be typed.
		/// </summary>
		bool IKeyboardTarget.Return() {
			if (Shell == null)
				return true;

			Shell.Submit();
			_version = -1;

			return false;
		}

		/// <summary>
		/// Keys of the keyboard that act like the ones of a shell: the arrows walk the history, tab completes, and
		/// the control combinations interrupt, clear or edit the line - the same calls the machine keyboard makes
		/// in <see cref="UpdateKeys"/>. Returning <c>true</c> keeps the key from being typed into the line.
		/// </summary>
		bool IKeyboardTarget.Press(KeyboardKeyKind kind, string value, bool control, bool shift) {
			if (Shell == null || !Focused)
				return false;

			if (kind == KeyboardKeyKind.Character) {
				if (!control)
					return false;

				switch (value) {
					case "c":
						Shell.Cancel();
						break;
					case "l":
						Shell.ClearScreen();
						break;
					case "w":
						Shell.DeleteWord();
						break;
					case "u":
						Shell.KillLine();
						break;
					case "k":
						Shell.KillToEnd();
						break;
					default:
						return false;
				}

				_version = -1;
				return true;
			}

			switch (kind) {
				case KeyboardKeyKind.Up:
					Shell.RecallHistory(true);
					break;
				case KeyboardKeyKind.Down:
					Shell.RecallHistory(false);
					break;
				case KeyboardKeyKind.Tab:
					Shell.Complete();
					break;
				default:
					return false;
			}

			_version = -1;
			return true;
		}

		/// <summary>
		/// Commands the line being written can complete to. The view is the field the keyboard writes into, so
		/// the words come from the commands registered in the terminal rather than from a built-in dictionary.
		/// <para>
		/// A word that is already a command is not offered again: the line is complete, and a suggestion that
		/// repeats what was typed only gets in the way of the next one.
		/// </para>
		/// </summary>
		IReadOnlyList<string> IKeyboardSuggestions.Suggest(string word, string text, int count) {
			if (count <= 0 || Main.Instance == null)
				return Array.Empty<string>();

			if (string.IsNullOrWhiteSpace(text))
				return Commands(count);

			var words = Main.Instance.AutoComplete(text);

			if (words == null || words.Length == 0)
				return Array.Empty<string>();

			var result = new List<string>(count);

			foreach (var candidate in words) {
				if (result.Count >= count)
					break;

				if (string.IsNullOrEmpty(candidate) || result.Contains(candidate))
					continue;

				if (!string.IsNullOrEmpty(word) && candidate.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0)
					continue;

				if (string.Equals(candidate, word, StringComparison.OrdinalIgnoreCase))
					continue;

				result.Add(candidate);
			}

			return result;
		}

		private static IReadOnlyList<string> Commands(int count) {
			var names = new List<string>(count) { "help" };

			foreach (var command in Main.Instance.GetRegistered()) {
				if (command is not IHelper helper)
					continue;

				var name = helper.GetName();

				if (string.IsNullOrEmpty(name) || names.Contains(name))
					continue;

				names.Add(name);
			}

			if (names.Count > 1)
				names.Sort(1, names.Count - 1, StringComparer.OrdinalIgnoreCase);

			if (names.Count > count)
				names.RemoveRange(count, names.Count - count);

			return names;
		}

		#endregion

		/// <summary>
		/// Scroll of the wheel, in lines: it goes to the scrollback of the terminal, and a write brings the
		/// view back to the live grid (typing always happens at the prompt, like a shell).
		/// </summary>
		public void Scroll(int lines) {
			if (lines == 0 || Emulator == null)
				return;

			Emulator.Buffer.Scroll(lines);
			_version = -1;
		}

		/// <summary>Changes the size of the characters: the grid is measured again on the next frame.</summary>
		public void SetFontSize(float size) {
			FontSize = Mathf.Max(4f, size);
			_size    = new Vector2(-1f, -1f);
			_version = -1;
		}

		/// <summary>Drag of the content, in pixels: converted to lines of the grid.</summary>
		public void Drag(float pixels) {
			if (Emulator == null || Mathf.Approximately(_lineHeight, 0f))
				return;

			_dragPixels += pixels;

			var lines = Mathf.RoundToInt(_dragPixels / _lineHeight);

			if (lines == 0)
				return;

			_dragPixels -= lines * _lineHeight;
			Scroll(lines);
		}

		/// <summary>
		/// Press anywhere in the window: it takes the keyboard, and a press on the line of the prompt puts the
		/// caret under the cell that was clicked, the way a click moves it in an editor.
		/// </summary>
		public void Press(PointerEventData pointer) {
			TakeFocus();

			if (Emulator == null || Shell == null || pointer == null || !Focused)
				return;

			if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, pointer.position, pointer.pressEventCamera, out var local))
				return;

			var area   = _rect.rect;
			var width  = FontSize * TerminalRenderer.CELL_ADVANCE;
			var column = Mathf.FloorToInt((local.x - area.xMin) / Mathf.Max(1f, width));
			var row    = Mathf.FloorToInt((area.yMax - local.y) / Mathf.Max(1f, _lineHeight));

			Shell.PlaceCaret(row - Emulator.Buffer.ScrollOffset, column);
		}

		/// <summary>
		/// The terminal keeps the keys while it is the view on screen, until something else takes them: a field
		/// of the UI, or a press outside of the window. The page is told about it, so it can show the state.
		/// </summary>
		private void UpdateFocus() {
			if (Pressed())
				_pressFrame = Time.frameCount;
			else if (_pressFrame >= 0 && Time.frameCount > _pressFrame) {
				// A frame later the handler of the window has run, if the press was meant for it.
				if (!_windowPressed)
					_lostFocus = true;

				_pressFrame    = -1;
				_windowPressed = false;
			}

			var focused = Focused;

			SuppressNavigation(focused);

			if (focused == _focused)
				return;

			_focused = focused;
			_version = -1;
		}

		/// <summary>Turns the navigation of the event system off while the terminal holds the keyboard.</summary>
		private static void SuppressNavigation(bool focused) {
			var system = EventSystem.current;

			if (system && system.sendNavigationEvents == focused)
				system.sendNavigationEvents = !focused;
		}

		/// <summary>A press of the primary pointer this frame, which was not meant for the terminal.</summary>
		private bool Pressed() {
			if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
				return true;

			return Pointer.current != null && Pointer.current.press.wasPressedThisFrame;
		}

		#endregion

		#region Keyboard

		private void OnText(char glyph) {
			if (!Focused || glyph < ' ' || glyph == '\u007f')
				return;

			_textStamp++;

			Shell.Insert(glyph.ToString());
		}

		private void HandleKeys() {
			if (!Focused)
				return;

			var keyboard = Keyboard.current;

			if (keyboard == null)
				return;

			var control = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;

			if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
				Shell.Submit();
			else if (Repeating(keyboard, Key.Backspace))
				Shell.Backspace();
			else if (Repeating(keyboard, Key.Delete))
				Shell.Delete();
			else if (Repeating(keyboard, Key.LeftArrow))
				Shell.MoveCaret(-1);
			else if (Repeating(keyboard, Key.RightArrow))
				Shell.MoveCaret(1);
			else if (keyboard.homeKey.wasPressedThisFrame)
				Shell.MoveHome();
			else if (keyboard.endKey.wasPressedThisFrame)
				Shell.MoveEnd();
			else if (Repeating(keyboard, Key.UpArrow))
				Shell.RecallHistory(true);
			else if (Repeating(keyboard, Key.DownArrow))
				Shell.RecallHistory(false);
			else if (keyboard.tabKey.wasPressedThisFrame)
				Shell.Complete(!(keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed));
			else if (control && keyboard.spaceKey.wasPressedThisFrame)
				Shell.Complete();
			else if (control && keyboard.lKey.wasPressedThisFrame)
				Shell.ClearScreen();
			else if (control && keyboard.cKey.wasPressedThisFrame)
				Shell.Cancel();
			else if (control && keyboard.uKey.wasPressedThisFrame)
				Shell.KillLine();
			else if (control && keyboard.kKey.wasPressedThisFrame)
				Shell.KillToEnd();
			else if (control && keyboard.wKey.wasPressedThisFrame)
				Shell.DeleteWord();
			else if (control && keyboard.aKey.wasPressedThisFrame)
				Shell.MoveHome();
			else if (control && keyboard.eKey.wasPressedThisFrame)
				Shell.MoveEnd();
			else if (control && keyboard.vKey.wasPressedThisFrame)
				Paste();

			PollPrintable(keyboard);
		}

		/// <summary>
		/// Last resort of the typing: when the text input of the machine said nothing this frame, the keys
		/// that produce a character are translated here, so a terminal stays usable even without it.
		/// </summary>
		private void PollPrintable(Keyboard keyboard) {
			if (_textStamp != _textSeen) {
				_textSeen = _textStamp;
				return;
			}

			if (!Shell.Editing)
				return;

			var shift = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

			foreach (var pair in Printable) {
				if (!keyboard[pair.Key].wasPressedThisFrame)
					continue;

				var glyph = shift ? pair.Shifted : pair.Plain;
				if (glyph != '\0')
					Shell.Insert(glyph.ToString());

				return;
			}

			if (keyboard.spaceKey.wasPressedThisFrame)
				Shell.Insert(" ");
		}

		private void Paste() {
			string text;

			try {
				text = GUIUtility.systemCopyBuffer;
			} catch {
				return;
			}

			if (string.IsNullOrEmpty(text))
				return;

			var clean = new StringBuilder(text.Length);

			foreach (var glyph in text) {
				if (glyph == '\r' || glyph == '\n' || glyph == '\t')
					continue;

				if (glyph >= ' ')
					clean.Append(glyph);
			}

			Shell.Insert(clean.ToString());
		}

		/// <summary>Repeats an editing key while it is held down, like the auto-repeat of a terminal.</summary>
		private bool Repeating(Keyboard keyboard, Key key) {
			if (keyboard[key].wasPressedThisFrame) {
				_repeatKey  = key;
				_repeatNext = Time.unscaledTime + RepeatDelay;

				return true;
			}

			if (_repeatKey != key)
				return false;

			if (!keyboard[key].isPressed) {
				_repeatKey = Key.None;
				return false;
			}

			if (Time.unscaledTime < _repeatNext)
				return false;

			_repeatNext = Time.unscaledTime + RepeatRate;

			return true;
		}

		/// <summary>A field of the UI owns the keyboard: the terminal must not take the keys as well.</summary>
		private static bool FieldFocused() {
			var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;

			return selected
				&& (selected.GetComponent<TMP_InputField>() || selected.GetComponent<UnityEngine.UI.InputField>());
		}

		private static readonly (Key Key, char Plain, char Shifted)[] Printable = {
			(Key.A, 'a', 'A'),
			(Key.B, 'b', 'B'),
			(Key.C, 'c', 'C'),
			(Key.D, 'd', 'D'),
			(Key.E, 'e', 'E'),
			(Key.F, 'f', 'F'),
			(Key.G, 'g', 'G'),
			(Key.H, 'h', 'H'),
			(Key.I, 'i', 'I'),
			(Key.J, 'j', 'J'),
			(Key.K, 'k', 'K'),
			(Key.L, 'l', 'L'),
			(Key.M, 'm', 'M'),
			(Key.N, 'n', 'N'),
			(Key.O, 'o', 'O'),
			(Key.P, 'p', 'P'),
			(Key.Q, 'q', 'Q'),
			(Key.R, 'r', 'R'),
			(Key.S, 's', 'S'),
			(Key.T, 't', 'T'),
			(Key.U, 'u', 'U'),
			(Key.V, 'v', 'V'),
			(Key.W, 'w', 'W'),
			(Key.X, 'x', 'X'),
			(Key.Y, 'y', 'Y'),
			(Key.Z, 'z', 'Z'),
			(Key.Digit1, '1', '!'),
			(Key.Digit2, '2', '@'),
			(Key.Digit3, '3', '#'),
			(Key.Digit4, '4', '$'),
			(Key.Digit5, '5', '%'),
			(Key.Digit6, '6', '^'),
			(Key.Digit7, '7', '&'),
			(Key.Digit8, '8', '*'),
			(Key.Digit9, '9', '('),
			(Key.Digit0, '0', ')'),
			(Key.Minus, '-', '_'),
			(Key.Equals, '=', '+'),
			(Key.LeftBracket, '[', '{'),
			(Key.RightBracket, ']', '}'),
			(Key.Semicolon, ';', ':'),
			(Key.Quote, '\'', '"'),
			(Key.Comma, ',', '<'),
			(Key.Period, '.', '>'),
			(Key.Slash, '/', '?'),
			(Key.Backslash, '\\', '|'),
			(Key.Backquote, '`', '~')
		};

		#endregion
	}

	/// <summary>
	/// Pointer of the window of the terminal, bubbled up from the frame, the console or the title: a press hands
	/// the keyboard back, the wheel and the drag walk the scrollback of the terminal.
	/// </summary>
	[DisallowMultipleComponent]
	internal sealed class TerminalWindowPress : MonoBehaviour, IPointerDownHandler, IScrollHandler, IBeginDragHandler, IDragHandler {
		/// <summary>Lines of the scrollback moved by a notch of the wheel.</summary>
		private const int WHEEL_LINES = 3;

		public System.Action<PointerEventData> Pressed;
		public System.Action<int> Scrolled;
		public System.Action<float> Dragged;

		private Vector2 _origin;

		public void OnPointerDown(PointerEventData eventData)
			=> Pressed?.Invoke(eventData);

		public void OnScroll(PointerEventData eventData) {
			var delta = eventData.scrollDelta.y;

			if (!Mathf.Approximately(delta, 0f))
				Scrolled?.Invoke(delta > 0f ? WHEEL_LINES : -WHEEL_LINES);
		}

		public void OnBeginDrag(PointerEventData eventData)
			=> _origin = eventData.position;

		/// <summary>Dragging the content down shows older lines, like dragging a scroll view.</summary>
		public void OnDrag(PointerEventData eventData) {
			var position = eventData.position;

			Dragged?.Invoke(position.y - _origin.y);
			_origin = position;
		}
	}
}
