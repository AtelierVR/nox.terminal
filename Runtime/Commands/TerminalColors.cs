using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Nox.Terminal.Commands {
	/// <summary>
	/// Colours a command accepts: <c>#RGB</c>, <c>#RRGGBB</c>, <c>#RRGGBBAA</c>, <c>rgb(r,g,b)</c> and the
	/// handful of names every palette knows.
	/// </summary>
	internal static class TerminalColors {
		private static readonly (string Name, Color Value)[] Table = {
			("black", Color.black),
			("white", Color.white),
			("gray", new Color(0.5f, 0.5f, 0.5f)),
			("grey", new Color(0.5f, 0.5f, 0.5f)),
			("silver", new Color(0.75f, 0.75f, 0.75f)),
			("red", new Color(0.8f, 0.19f, 0.19f)),
			("orange", new Color(1f, 0.55f, 0.1f)),
			("yellow", new Color(0.9f, 0.9f, 0.06f)),
			("lime", new Color(0.05f, 0.75f, 0.05f)),
			("green", new Color(0.05f, 0.48f, 0.47f)),
			("cyan", new Color(0.07f, 0.72f, 0.8f)),
			("blue", new Color(0.14f, 0.45f, 0.78f)),
			("purple", new Color(0.74f, 0.25f, 0.74f)),
			("magenta", new Color(0.84f, 0.44f, 0.84f)),
			("pink", new Color(1f, 0.6f, 0.8f)),
			("brown", new Color(0.55f, 0.35f, 0.2f)),
			("navy", new Color(0.05f, 0.1f, 0.35f)),
			("teal", new Color(0.05f, 0.4f, 0.4f))
		};

		private static readonly Dictionary<string, Color> _named = Build();

		/// <summary>Names the completion offers, in the order of the table.</summary>
		public static readonly string[] Names = Array.ConvertAll(Table, entry => entry.Name);

		private static Dictionary<string, Color> Build() {
			var named = new Dictionary<string, Color>(Table.Length, StringComparer.OrdinalIgnoreCase);

			foreach (var entry in Table)
				named[entry.Name] = entry.Value;

			return named;
		}

		public static bool TryParse(string text, out Color color) {
			color = default;

			if (string.IsNullOrWhiteSpace(text))
				return false;

			text = text.Trim();

			if (_named.TryGetValue(text, out color))
				return true;

			if (TryParseRgbFunction(text, out color))
				return true;

			if (!text.StartsWith("#"))
				text = "#" + text;

			return ColorUtility.TryParseHtmlString(text, out color);
		}

		/// <summary>The <c>rgb(255, 128, 0)</c> form, which is what people copy from a colour picker.</summary>
		private static bool TryParseRgbFunction(string text, out Color color) {
			color = default;

			var open = text.IndexOf('(');

			if (open <= 0 || !text.EndsWith(")") || !text.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
				return false;

			var parts = text.Substring(open + 1, text.Length - open - 2).Split(',');

			if (parts.Length < 3)
				return false;

			var channels = new float[3];

			for (var index = 0; index < 3; index++) {
				if (!byte.TryParse(parts[index].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
					return false;

				channels[index] = value / 255f;
			}

			color = new Color(channels[0], channels[1], channels[2], 1f);
			return true;
		}

		public static string ToHex(Color color)
			=> "#" + ColorUtility.ToHtmlStringRGB(color);
	}
}
