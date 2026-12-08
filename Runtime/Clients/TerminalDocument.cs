using System;
using System.Collections.Generic;
using System.Globalization;
using Nox.CCK.Language;
using Nox.CCK.Utils;
using Nox.Terminal.Commands;
using Nox.Terminal.Emulation;
using Nox.Terminal.Runtime;
using Nox.UI.Declarative;
using Nox.UI.Declarative.Layouts;
using UnityEngine;

namespace Nox.Terminal.Clients {
	/// <summary>
	/// Declarative terminal page: the header of the terminal, then a console that is a real terminal, a grid of
	/// columns x rows drawn by <see cref="TerminalView"/> from the cells of <see cref="TerminalEmulator"/>, under a
	/// shell (<see cref="TerminalShell"/>) that prints the prompt and echoes what is typed.
	/// It is also the <see cref="IContext"/> handed over to the commands.
	/// </summary>
	public sealed class TerminalDocument : UiDocument, IContext {
		private const float DEFAULT_FONT_SIZE = 20f;
		private const string FONT_SIZE_TOKEN = "@number/size-caption";
		private const string FOREGROUND_TOKEN = "@color/text";
		private const string BACKGROUND_TOKEN = "@color/scrim";

		/// <summary>Variables of the terminal that drive its look, the way a shell reads them.</summary>
		private const string FOREGROUND_VARIABLE = "FG";
		private const string BACKGROUND_VARIABLE = "BG";
		private const string FONT_VARIABLE = "FONT";
		private const string LANGUAGE_VARIABLE = "LANG";

		/// <summary>Key of the page in the document registry and in a <c>menu_goto</c>.</summary>
		public static string GetStaticKey()
			=> "terminal";

		internal static IDocument Create(Nox.UI.Declarative.IContext context)
		  => context?.Path == GetStaticKey()
			  ? new TerminalDocument(context).Build()
		   : null;

		public override string Path
			=> GetStaticKey();

		private readonly Dictionary<string, object> _environments = new();
		private readonly Action<GameObject> _attachConsole;
		private readonly Action<GameObject> _attachWindow;

		private readonly TerminalEmulator _emulator;
		private readonly TerminalShell _shell;

		private UI.Declarative.IContext _context;
		private Dictionary<string, object> _arguments = new();
		private int _menuId;
		private string _title;
		private string _draft;
		private TerminalView _view;

		private readonly Color32 _themeFore;
		private readonly Color32 _themeBack;
		private readonly float _defaultFontSize;

		private float _fontSize;

		public TerminalDocument(UI.Declarative.IContext context) : base(context) {
			_themeFore = ResolveColor(FOREGROUND_TOKEN, Color.white);
			_themeBack = ResolveColor(BACKGROUND_TOKEN, Color.black);

			_emulator = new TerminalEmulator(80, 24, _themeFore, _themeBack);
			_shell = new TerminalShell(_emulator, this);
			_attachConsole = AttachConsole;
			_attachWindow = AttachWindow;

			_defaultFontSize = ResolveNumber(FONT_SIZE_TOKEN, DEFAULT_FONT_SIZE);
			_fontSize = _defaultFontSize;

			// The look of the terminal is its environment: what the commands set is what <c>env</c> shows.
			_environments[FOREGROUND_VARIABLE] = TerminalColors.ToHex(_themeFore);
			_environments[BACKGROUND_VARIABLE] = TerminalColors.ToHex(_themeBack);
			_environments[FONT_VARIABLE] = _defaultFontSize;
		}

		public override UiNode Render(UI.Declarative.IContext context) {
			_context = context;

			ApplyArguments(context);

			_environments[LANGUAGE_VARIABLE] = LanguageManager.CurrentLanguage;

			return Ui.Styled(TerminalStyles.Sheet, Surface());
		}

		#region Lifecycle

		public override void Dispose() {
			_context = null;
			_arguments = null;
		}

		private void ApplyArguments(UI.Declarative.IContext context) {
			var arguments = context.Arguments;

			if (ReferenceEquals(_arguments, arguments))
				return;

			_arguments = arguments;
			_draft = context.Get<string>("draft");
		}

		#endregion

		#region Layout

		private UiNode Surface() {
			var card = UiLayout.Card(
				1f,
				UiLayout.Header(TitleNode(), PageIcon(), false),
				Ui.Element(
					"panel",
					Ui.Props(
						("width", "fill"),
						("height", "@dimen/gap-lg"),
						("raycast", false)
					),
					(IEnumerable<UiNode>)null
				),
				Console()
			);

			// Any press on the window hands the keyboard back to the terminal.
			card.Props["attach"] = _attachWindow;

			return card;
		}

		private static Sprite PageIcon()
			=> Client.GetAsset<Sprite>("ui:icons/terminal.png");

		private string CurrentTitle
			=> string.IsNullOrEmpty(_title)
				? LanguageManager.Get("terminal.page.title.default")
				: _title;

		private UiNode TitleNode()
			=> Ui.Text(
				"@localizations/terminal.page.title",
				Ui.Props(
					("style", UiLayout.TITLE_STYLE),
					("width", "fill"),
					("args", new object[] { CurrentTitle })
				)
			);

		/// <summary>
		/// The console: the plate of the terminal and, inside it, the grid itself. Nothing else lives there, the
		/// prompt is written on the grid by the shell, so the whole surface is columns x rows of characters.
		/// </summary>
		private UiNode Console()
			=> Ui.Column(
				ConsoleProps(),
				Ui.Element(
					"panel",
					Ui.Props(
						("width", "fill"),
						("height", "fill"),
						("raycast", false),
						("attach", _attachConsole)
					),
					(IEnumerable<UiNode>)null
				)
			);

		/// <summary>
		/// Props of the plate: the style of the console, with the background the <c>color</c> command may have
		/// chosen painted on it as well, so the whole surface follows the grid.
		/// </summary>
		private UiProps ConsoleProps() {
			var props = Ui.Props(
				("style", TerminalStyles.CONSOLE),
				("width", "fill"),
				("height", "fill"),
				("gap", 0),
				("padding", "@dimen/padding-md"),
				("align", "top-left")
			);

			if (_environments.ContainsKey(BACKGROUND_VARIABLE))
				props["background"] = Background;

			return props;
		}

		/// <summary>
		/// The grid is rendered by the view, which also owns the keyboard of the shell: the page only hands it
		/// the emulator and the shell, so the log survives leaving and coming back to the terminal.
		/// </summary>
		private void AttachConsole(GameObject console) {
			var view = console.GetOrAddComponent<TerminalView>();

			view.Emulator = _emulator;
			view.Shell = _shell;
			view.FontSize = _fontSize;
			_view = view;

			if (string.IsNullOrEmpty(_draft))
				return;

			_shell.Start();
			_shell.SetLine(_draft);
			_draft = null;
		}

		/// <summary>
		/// The window is built before the console it holds: the handlers are only wired once, and they look the
		/// view up when they run.
		/// </summary>
		private void AttachWindow(GameObject window) {
			var input = window.GetOrAddComponent<TerminalWindowPress>();

			input.Pressed = pointer => _view?.Press(pointer);
			input.Scrolled = lines => _view?.Scroll(lines);
			input.Dragged = pixels => _view?.Drag(pixels);
		}

		private static Color32 ResolveColor(string reference, Color fallback)
			=> UiStyles.TryResolve(reference, out var value) && value is Color color
				? color
				: fallback;

		private static float ResolveNumber(string reference, float fallback) {
			if (!UiStyles.TryResolve(reference, out var value) || value == null)
				return fallback;

			return float.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
				? number
				: fallback;
		}

		#endregion

		#region Output

		public void Print(string message) {
			if (string.IsNullOrEmpty(message))
				return;

			_emulator.Feed(message);
		}

		public void PrintLn(string message)
			=> Print(message + "\n");

		/// <summary>Empties the screen, the way <c>clear</c> and Ctrl+L do: the prompt of the shell stays.</summary>
		public void Clear()
			=> _shell.ClearScreen();

		public string GetTitle()
			=> CurrentTitle;

		public void SetTitle(string title) {
			_title = title;

			Invalidate();
		}

		#endregion

		#region Context

		public int GetId()
			=> _menuId;

		public Dictionary<string, object> GetEnvironments()
			=> _environments;

		public T GetEnvironment<T>(string key, T defaultValue = default)
			=> _environments.TryGetValue(key.ToUpperInvariant(), out var value) && value is T typed
				? typed
				: defaultValue;

		public void SetEnvironment(string key, object value) {
			key = key.ToUpperInvariant();

			if (value == null)
				_environments.Remove(key);
			else
				_environments[key] = value;

			ApplyEnvironment(key);
		}

		public object GetResult()
			=> GetEnvironment<object>("result");

		public void SetResult(object result)
			=> SetEnvironment("result", result);

		public bool CanPrinting()
			=> GetEnvironment("print_executing", true);

		public void SetPrinting(bool printing)
			=> SetEnvironment("print_executing", printing);

		#endregion

		#region Console

		public Color Foreground
			=> EnvironmentColor(FOREGROUND_VARIABLE, _themeFore);

		public Color Background
			=> EnvironmentColor(BACKGROUND_VARIABLE, _themeBack);

		/// <summary>
		/// The variables the terminal itself understands are applied as soon as they are set, so <c>setenv FG</c>
		/// does what the <c>color</c> command does, and <c>env</c> tells the look of the terminal. Dropping one
		/// of them gives the default back, and the variable is written again with what the terminal now uses.
		/// </summary>
		private void ApplyEnvironment(string key) {
			switch (key) {
				case FOREGROUND_VARIABLE:
				case BACKGROUND_VARIABLE:
					_emulator.SetColors(Foreground, Background);

					_environments[FOREGROUND_VARIABLE] = TerminalColors.ToHex(Foreground);
					_environments[BACKGROUND_VARIABLE] = TerminalColors.ToHex(Background);

					Invalidate();
					break;
				case FONT_VARIABLE:
					_fontSize = EnvironmentNumber(FONT_VARIABLE, _defaultFontSize, FontCommand.MIN_SIZE, FontCommand.MAX_SIZE);
					_environments[FONT_VARIABLE] = _fontSize;

					_view?.SetFontSize(_fontSize);
					break;
				case LANGUAGE_VARIABLE:
					if (_environments.TryGetValue(LANGUAGE_VARIABLE, out var language) && language != null)
						LanguageCommand.TryApply(language.ToString());

					break;
			}
		}

		private Color EnvironmentColor(string variable, Color fallback) {
			if (!_environments.TryGetValue(variable, out var value) || value == null)
				return fallback;

			return TerminalColors.TryParse(value.ToString(), out var color) ? color : fallback;
		}

		private float EnvironmentNumber(string variable, float fallback, float min, float max) {
			if (!_environments.TryGetValue(variable, out var value) || value == null)
				return fallback;

			return float.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
				? Mathf.Clamp(number, min, max)
				: fallback;
		}

		#endregion
	}
}
