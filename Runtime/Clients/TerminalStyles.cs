using Nox.CCK.Theme;
using Nox.UI.Declarative;
using UnityEngine;

namespace Nox.Terminal.Clients {
	/// <summary>
	/// Stylesheet of the terminal page. It is scoped to the document root (see <see cref="Ui.Styled"/>) so its
	/// tokens are resolved for the whole page, and every value that already exists in the theme is referenced
	/// through its token instead of being repeated here.
	/// </summary>
	internal static class TerminalStyles {
		/// <summary>Reference of the style, as written in the nodes.</summary>
		public const string CONSOLE = "@style/terminal-console";

		private static UiStyleSheet _sheet;

		public static UiStyleSheet Sheet
			=> _sheet != null
				? _sheet
				: _sheet = Build();

		/// <summary>
		/// Key of a style inside a sheet: the <c>@</c> only marks a reference in a node, the sheet stores the
		/// bare key (this is what <c>UiStyles.TryResolveStyle</c> looks up).
		/// </summary>
		private static string Key(string reference)
			=> reference.Length > 0 && reference[0] == UiStyles.PREFIX
				? reference.Substring(1)
				: reference;

		private static UiStyleSheet Build() {
			var sheet = ScriptableObject.CreateInstance<UiStyleSheet>();
			sheet.name      = "[Terminal Stylesheet]";
			sheet.hideFlags = HideFlags.DontSave;

			// The console takes the scrim of the theme: black with a light ink, light with a dark ink, so the
			// log stays readable under every theme. It clips its rounded shape over the scroll and the prompt.
			sheet.SetStyle(
				Key(CONSOLE),
				("src", "@drawable/panel"),
				("slice", "true"),
				("ppu", "@number/ppu-lg"),
				("background", "@color/scrim"),
				("mask", "true"),
				("raycast", "true")
			);

			return sheet;
		}
	}
}
