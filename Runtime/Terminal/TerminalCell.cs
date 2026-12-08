using System;
using UnityEngine;

namespace Nox.Terminal.Emulation {
	[Flags]
	internal enum TerminalAttributes : byte {
		None = 0,
		Bold = 1 << 0,
		Dim = 1 << 1,
		Italic = 1 << 2,
		Underline = 1 << 3,
		Blink = 1 << 4,
		Reverse = 1 << 5,
		Hidden = 1 << 6,
		Strike = 1 << 7
	}

	/// <summary>One character of the grid, with everything the escape sequences of the shell can set on it.</summary>
	internal struct TerminalCell {
		public char Glyph;
		public Color32 Fore;
		public Color32 Back;
		public TerminalAttributes Attributes;

		public bool IsBlank(Color32 background)
			=> Glyph == ' '
				&& Attributes == TerminalAttributes.None
				&& Back.r == background.r
				&& Back.g == background.g
				&& Back.b == background.b
				&& Back.a == background.a;
	}
}
