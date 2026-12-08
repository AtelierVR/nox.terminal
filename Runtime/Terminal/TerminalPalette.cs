using UnityEngine;

namespace Nox.Terminal.Emulation {
	/// <summary>Colours of the SGR sequences: the sixteen of the terminal, the 6x6x6 cube and the grey ramp.</summary>
	internal static class TerminalPalette {
		private static readonly Color32[] _basic = {
			new(0, 0, 0, 255),
			new(205, 49, 49, 255),
			new(13, 188, 121, 255),
			new(229, 229, 16, 255),
			new(36, 114, 200, 255),
			new(188, 63, 188, 255),
			new(17, 168, 205, 255),
			new(229, 229, 229, 255),
			new(102, 102, 102, 255),
			new(241, 76, 76, 255),
			new(35, 209, 139, 255),
			new(245, 245, 67, 255),
			new(59, 142, 234, 255),
			new(214, 112, 214, 255),
			new(41, 184, 219, 255),
			new(255, 255, 255, 255)
		};

		public static Color32 Index(int index) {
			if (index < 0)
				return _basic[7];

			if (index < 16)
				return _basic[index];

			if (index < 232) {
				var cube = index - 16;

				return new Color32(
					Ramp(cube / 36),
					Ramp(cube / 6 % 6),
					Ramp(cube % 6),
					255
				);
			}

			if (index < 256) {
				var grey = (byte)(8 + (index - 232) * 10);

				return new Color32(grey, grey, grey, 255);
			}

			return _basic[7];
		}

		private static byte Ramp(int step)
			=> step <= 0
				? (byte)0
				: (byte)(55 + step * 40);
	}
}
