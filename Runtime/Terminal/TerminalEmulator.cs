using System.Globalization;
using System.Text;
using UnityEngine;

namespace Nox.Terminal.Emulation {
	/// <summary>
	/// A VT100-flavoured terminal: the text fed to <see cref="Feed"/> is written on a grid, the control
	/// characters move the cursor and the escape sequences (<c>ESC [ ... m</c>) set the colours and the
	/// attributes. It is what the commands of the terminal print into, so <c>echo "\e[31mred\e[0m"</c> works.
	/// </summary>
	internal sealed class TerminalEmulator {
		private enum State {
			Ground,
			Escape,
			Control,
			Osc
		}

		public readonly TerminalBuffer Buffer;

		public int Version
			=> Buffer.Version;

		public int CursorColumn
			=> Buffer.CursorColumn;

		public int CursorRow
			=> Buffer.CursorRow;

		public int ScrollCount
			=> Buffer.ScrollCount;

		public Color32 DefaultFore
			=> Buffer.DefaultFore;

		public Color32 DefaultBack
			=> Buffer.DefaultBack;

		private readonly StringBuilder _parameters = new(16);

		private State _state;
		private char _lastPrinted;

		public TerminalEmulator(int columns, int rows, Color32 fore, Color32 back)
			=> Buffer = new TerminalBuffer(columns, rows, fore, back);

		public void Resize(int columns, int rows)
			=> Buffer.Resize(columns, rows);

		/// <summary>Changes the colours of the terminal, existing lines included.</summary>
		public void SetColors(Color32 fore, Color32 back)
			=> Buffer.SetDefaults(fore, back);

		public void Clear() {
			Buffer.Reset();
			Buffer.SetCursor(0, 0);
		}

		public void Feed(string text) {
			if (string.IsNullOrEmpty(text))
				return;

			foreach (var glyph in text)
				Step(glyph);
		}

		private void Step(char glyph) {
			switch (_state) {
				case State.Osc:
					if (glyph == '\a')
						_state = State.Ground;
					else if (glyph == '\u001b')
						_state = State.Escape;

					return;
				case State.Escape:
					StepEscape(glyph);
					return;
				case State.Control:
					StepControl(glyph);
					return;
			}

			switch (glyph) {
				case '\u001b':
					_state = State.Escape;
					return;
				case '\n':
					Buffer.CarriageReturn();
					Buffer.NewLine();
					_lastPrinted = glyph;
					return;
				case '\r':
					Buffer.CarriageReturn();
					_lastPrinted = glyph;
					return;
				case '\b':
					Buffer.Backspace();
					_lastPrinted = glyph;
					return;
				case '\t':
					Buffer.Tab();
					_lastPrinted = glyph;
					return;
			}

			if (glyph < ' ' || glyph == '\u007f')
				return;

			Buffer.Put(glyph);
			_lastPrinted = glyph;
		}

		private void StepEscape(char glyph) {
			_state = State.Ground;

			switch (glyph) {
				case '[':
					_parameters.Clear();
					_state = State.Control;
					break;
				case ']':
					_state = State.Osc;
					break;
				case 'D':
					Buffer.NewLine();
					break;
				case 'E':
					Buffer.CarriageReturn();
					Buffer.NewLine();
					break;
				case 'M':
					if (Buffer.CursorRow > 0)
						Buffer.MoveCursor(0, -1);
					break;
				case 'c':
					Clear();
					break;
			}
		}

		private void StepControl(char glyph) {
			if (glyph >= '0' && glyph <= '9' || glyph == ';' || glyph == '?' || glyph == ':') {
				_parameters.Append(glyph);
				return;
			}

			if (glyph >= '@' && glyph <= '~') {
				_state = State.Ground;
				Dispatch(glyph, _parameters.ToString());
				_parameters.Clear();
			}
		}

		private void Dispatch(char final, string parameters) {
			switch (final) {
				case 'm':
					ApplyStyle(parameters);
					break;
				case 'J':
					Buffer.EraseInDisplay(Param(parameters, 0, 0));
					break;
				case 'K':
					Buffer.EraseInLine(Param(parameters, 0, 0));
					break;
				case 'H':
				case 'f':
					Buffer.SetCursor(Param(parameters, 1, 1) - 1, Param(parameters, 0, 1) - 1);
					break;
				case 'A':
					Buffer.MoveCursor(0, -Mathf.Max(1, Param(parameters, 0, 1)));
					break;
				case 'B':
					Buffer.MoveCursor(0, Mathf.Max(1, Param(parameters, 0, 1)));
					break;
				case 'C':
					Buffer.MoveCursor(Mathf.Max(1, Param(parameters, 0, 1)), 0);
					break;
				case 'D':
					Buffer.MoveCursor(-Mathf.Max(1, Param(parameters, 0, 1)), 0);
					break;
				case 'E':
					Buffer.NewLine();
					Buffer.CarriageReturn();
					break;
				case 'F':
					Buffer.CarriageReturn();
					Buffer.MoveCursor(0, -1);
					break;
				case 'G':
					Buffer.SetCursor(Param(parameters, 0, 1) - 1, Buffer.CursorRow);
					break;
				case 'S':
					for (var i = 0; i < Mathf.Max(1, Param(parameters, 0, 1)); i++)
						Buffer.ScrollUp();
					break;
			}
		}

		private void ApplyStyle(string parameters) {
			if (string.IsNullOrEmpty(parameters)) {
				Buffer.ResetPen();
				return;
			}

			var values = parameters.Split(';');

			for (var index = 0; index < values.Length; index++) {
				var value = Parse(values[index]);

				switch (value) {
					case 0:
						Buffer.ResetPen();
						break;
					case 1:
						Buffer.Attributes |= TerminalAttributes.Bold;
						break;
					case 2:
						Buffer.Attributes |= TerminalAttributes.Dim;
						break;
					case 3:
						Buffer.Attributes |= TerminalAttributes.Italic;
						break;
					case 4:
						Buffer.Attributes |= TerminalAttributes.Underline;
						break;
					case 5:
					case 6:
						Buffer.Attributes |= TerminalAttributes.Blink;
						break;
					case 7:
						Buffer.Attributes |= TerminalAttributes.Reverse;
						break;
					case 8:
						Buffer.Attributes |= TerminalAttributes.Hidden;
						break;
					case 9:
						Buffer.Attributes |= TerminalAttributes.Strike;
						break;
					case 21:
					case 22:
						Buffer.Attributes &= ~(TerminalAttributes.Bold | TerminalAttributes.Dim);
						break;
					case 23:
						Buffer.Attributes &= ~TerminalAttributes.Italic;
						break;
					case 24:
						Buffer.Attributes &= ~TerminalAttributes.Underline;
						break;
					case 25:
						Buffer.Attributes &= ~TerminalAttributes.Blink;
						break;
					case 27:
						Buffer.Attributes &= ~TerminalAttributes.Reverse;
						break;
					case 28:
						Buffer.Attributes &= ~TerminalAttributes.Hidden;
						break;
					case 29:
						Buffer.Attributes &= ~TerminalAttributes.Strike;
						break;
					case 39:
						Buffer.Fore = Buffer.DefaultFore;
						break;
					case 49:
						Buffer.Back = Buffer.DefaultBack;
						break;
					case 38:
					case 48:
						index = ApplyExtended(value == 38, values, index);
						break;
					default:
						if (value >= 30 && value <= 37)
							Buffer.Fore = TerminalPalette.Index(value - 30);
						else if (value >= 40 && value <= 47)
							Buffer.Back = TerminalPalette.Index(value - 40);
						else if (value >= 90 && value <= 97)
							Buffer.Fore = TerminalPalette.Index(value - 90 + 8);
						else if (value >= 100 && value <= 107)
							Buffer.Back = TerminalPalette.Index(value - 100 + 8);

						break;
				}
			}
		}

		/// <summary>Reads the <c>5;n</c> (256 colours) and <c>2;r;g;b</c> (true colour) forms of 38 and 48.</summary>
		private int ApplyExtended(bool foreground, string[] values, int index) {
			if (index + 1 >= values.Length)
				return index;

			var mode = Parse(values[index + 1]);

			if (mode == 5 && index + 2 < values.Length) {
				var color = TerminalPalette.Index(Parse(values[index + 2]));
				Paint(foreground, color);

				return index + 2;
			}

			if (mode == 2 && index + 4 < values.Length) {
				var color = new Color32(
					(byte)Mathf.Clamp(Parse(values[index + 2]), 0, 255),
					(byte)Mathf.Clamp(Parse(values[index + 3]), 0, 255),
					(byte)Mathf.Clamp(Parse(values[index + 4]), 0, 255),
					255
				);

				Paint(foreground, color);

				return index + 4;
			}

			return index + 1;
		}

		private void Paint(bool foreground, Color32 color) {
			if (foreground)
				Buffer.Fore = color;
			else
				Buffer.Back = color;
		}

		private static int Parse(string value)
			=> string.IsNullOrEmpty(value)
				? 0
				: int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
					? parsed
					: 0;

		private static int Param(string parameters, int index, int fallback) {
			if (string.IsNullOrEmpty(parameters))
				return fallback;

			var values = parameters.Split(';');

			return index < values.Length
				? Parse(values[index])
				: fallback;
		}
	}
}
