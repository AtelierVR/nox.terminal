using System.Globalization;
using System.Text;
using UnityEngine;

namespace Nox.Terminal.Emulation {
	/// <summary>
	/// Turns the grid of the terminal into the rich text of a single TMP label: every run of cells sharing a
	/// colour and the same attributes becomes one <c>&lt;color&gt;</c> / <c>&lt;mark&gt;</c> / style span, and
	/// a monospaced advance (<c>&lt;mspace&gt;</c>) keeps every column aligned whatever the font of the theme.
	/// </summary>
	internal static class TerminalRenderer {
		/// <summary>Advance of one cell, in em: what makes the grid monospaced.</summary>
		public const float CELL_ADVANCE = 0.6f;

		private const string HEX_DIGITS = "0123456789ABCDEF";
		private const char NO_BREAK_SPACE = '\u00A0';
		private const char CURSOR_GLYPH = '_';

		private static readonly StringBuilder Run = new(256);

		public static void Build(TerminalEmulator emulator, bool cursorVisible, StringBuilder output) {
			var buffer = emulator.Buffer;

			output.Clear();
			output.Append("<mspace=")
				.Append(CELL_ADVANCE.ToString("0.###", CultureInfo.InvariantCulture))
				.Append("em>");

			for (var row = 0; row < buffer.Rows; row++) {
				if (row > 0)
					output.Append('\n');

				var last = LastColumn(buffer, row);

				if (cursorVisible && buffer.CursorRow == row)
					last = Mathf.Max(last, buffer.CursorColumn);

				AppendRow(buffer, row, last, cursorVisible && buffer.CursorRow == row, output);
			}
		}

		private static int LastColumn(TerminalBuffer buffer, int row) {
			var last = buffer.Columns - 1;

			while (last >= 0 && buffer.Cell(last, row).IsBlank(buffer.DefaultBack))
				last--;

			return last;
		}

		private static void AppendRow(
			TerminalBuffer buffer,
			int row,
			int last,
			bool cursorRow,
			StringBuilder output
		) {
			var column = 0;

			while (column <= last) {
				var cell = Styles(buffer.Cell(column, row), buffer, cursorRow && buffer.CursorColumn == column);
				var stop = column + 1;

				while (stop <= last) {
					var next = Styles(buffer.Cell(stop, row), buffer, cursorRow && buffer.CursorColumn == stop);

					if (!Same(cell, next))
						break;

					stop++;
				}

				Run.Clear();

				for (var index = column; index < stop; index++) {
					var glyph = buffer.Cell(index, row).Glyph;
					var cursor = cursorRow && buffer.CursorColumn == index;

					if (cursor && glyph == ' ')
						Run.Append(CURSOR_GLYPH);
					else
						Run.Append(glyph == ' ' ? NO_BREAK_SPACE : glyph);
				}

				AppendRun(cell, Run, buffer.DefaultBack, output);
				column = stop;
			}
		}

		private struct RunStyle {
			public Color32 Fore;
			public Color32 Back;
			public TerminalAttributes Attributes;
		}

		private static RunStyle Styles(TerminalCell cell, TerminalBuffer buffer, bool cursor) {
			var style = new RunStyle {
				Fore       = cell.Fore,
				Back       = cell.Back,
				Attributes = cell.Attributes
			};

			if ((style.Attributes & TerminalAttributes.Reverse) != 0) {
				(style.Fore, style.Back) = (style.Back, style.Fore);
				style.Attributes &= ~TerminalAttributes.Reverse;
			}

			if ((style.Attributes & TerminalAttributes.Hidden) != 0) {
				style.Fore = style.Back;
				style.Attributes &= ~TerminalAttributes.Hidden;
			}

			if ((style.Attributes & TerminalAttributes.Dim) != 0) {
				style.Fore = Color32.Lerp(style.Fore, style.Back, 0.45f);
				style.Attributes &= ~TerminalAttributes.Dim;
			}

			if (!cursor)
				return style;

			if (cell.Glyph != ' ')
				(style.Fore, style.Back) = (style.Back, style.Fore);

			return style;
		}

		private static bool Same(RunStyle left, RunStyle right)
			=> left.Attributes == right.Attributes
				&& left.Fore.r == right.Fore.r
				&& left.Fore.g == right.Fore.g
				&& left.Fore.b == right.Fore.b
				&& left.Back.r == right.Back.r
				&& left.Back.g == right.Back.g
				&& left.Back.b == right.Back.b
				&& left.Back.a == right.Back.a;

		private static void AppendRun(RunStyle style, StringBuilder text, Color32 defaultBack, StringBuilder output) {
			if (text.Length == 0)
				return;

			output.Append("<color=#");
			AppendHex(output, style.Fore.r);
			AppendHex(output, style.Fore.g);
			AppendHex(output, style.Fore.b);
			output.Append('>');

			var attributes = style.Attributes;

			if ((attributes & TerminalAttributes.Bold) != 0)
				output.Append("<b>");
			if ((attributes & TerminalAttributes.Italic) != 0)
				output.Append("<i>");
			if ((attributes & TerminalAttributes.Underline) != 0)
				output.Append("<u>");
			if ((attributes & TerminalAttributes.Strike) != 0)
				output.Append("<s>");

			var marked = style.Back.r != defaultBack.r
				|| style.Back.g != defaultBack.g
				|| style.Back.b != defaultBack.b
				|| style.Back.a != defaultBack.a;

			if (marked) {
				output.Append("<mark=#");
				AppendHex(output, style.Back.r);
				AppendHex(output, style.Back.g);
				AppendHex(output, style.Back.b);
				AppendHex(output, style.Back.a);
				output.Append('>');
			}

			var run = text.ToString();
			var escaped = run.IndexOf('<') >= 0 || run.IndexOf('&') >= 0;

			if (escaped)
				output.Append("<noparse>");

			output.Append(run);

			if (escaped)
				output.Append("</noparse>");

			if (marked)
				output.Append("</mark>");
			if ((attributes & TerminalAttributes.Strike) != 0)
				output.Append("</s>");
			if ((attributes & TerminalAttributes.Underline) != 0)
				output.Append("</u>");
			if ((attributes & TerminalAttributes.Italic) != 0)
				output.Append("</i>");
			if ((attributes & TerminalAttributes.Bold) != 0)
				output.Append("</b>");

			output.Append("</color>");
		}

		private static void AppendHex(StringBuilder output, byte value) {
			output.Append(HEX_DIGITS[(value >> 4) & 0xF]);
			output.Append(HEX_DIGITS[value & 0xF]);
		}
	}
}
