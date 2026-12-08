using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.Terminal.Emulation;
using Nox.Terminal.Runtime;
using UnityEngine;
using Logger = Nox.CCK.Utils.Logger;

namespace Nox.Terminal.Clients {
	/// <summary>
	/// The shell of the terminal: it prints the prompt, echoes what is typed on the grid, walks the history,
	/// completes the line, and runs the command when Enter is pressed. The line is redrawn from the prompt on
	/// every change, so editing anywhere in it looks exactly like a readline prompt.
	/// </summary>
	internal sealed class TerminalShell {
		private readonly TerminalEmulator _emulator;
		private readonly IContext _context;

		private readonly StringBuilder _line = new(128);

		private int _caret;

		private string[] _cycle = Array.Empty<string>();
		private int _cycleIndex = -1;
		private string _suggestion = string.Empty;
		private int _historyIndex;

		private string _draft = string.Empty;

		private int _promptRow = -1;
		private int _promptColumn;
		private bool _started;

		public bool Busy { get; private set; }

		/// <summary>The prompt is waiting for a line: the cursor belongs to the shell.</summary>
		public bool Editing
			=> _promptRow >= 0 && !Busy;

		public string Line
			=> _line.ToString();

		public int Caret
			=> _caret;

		public TerminalShell(TerminalEmulator emulator, IContext context) {
			_emulator = emulator;
			_context  = context;
		}

		/// <summary>Prompt of the shell, read every time so a change of language is taken at the next prompt.</summary>
		private static string PromptText
			=> LanguageManager.Get("terminal.page.prompt");

		public void Start() {
			if (_started)
				return;

			_started = true;
			Prompt();
		}

		public void Reset() {
			_started = false;
			_promptRow = -1;
			_line.Clear();
			_caret = 0;
		}

		/// <summary>Draws the prompt with an empty line, the way a shell does when it takes the hand back.</summary>
		public void Prompt() {
			_line.Clear();
			_caret = 0;
			ResetCycle();
			ResetHistoryIndex();

			var buffer = _emulator.Buffer;

			if (buffer.CursorColumn != 0)
				buffer.NewLine();

			_promptRow    = buffer.CursorRow;
			_promptColumn = 0;
			Redraw();
		}

		/// <summary>Puts a command in the prompt without running it.</summary>
		public void SetLine(string value) {
			_line.Clear();
			_line.Append(value ?? string.Empty);
			_caret = _line.Length;
			Redraw();
		}

		/// <summary>Types a command as if it came from the keyboard, then runs it.</summary>
		public void Type(string command) {
			if (Busy || _promptRow < 0)
				return;

			SetLine(command);
			Submit();
		}

		public void OnResize() {
			if (_promptRow < 0)
				return;

			_promptRow    = Mathf.Clamp(_promptRow, 0, _emulator.Buffer.Rows - 1);
			_promptColumn = 0;
			Redraw();
		}

		#region Editing

		public void Insert(string text) {
			if (!Editing || string.IsNullOrEmpty(text))
				return;

			ResetCycle();

			_line.Insert(_caret, text);
			_caret += text.Length;
			Redraw();
		}

		public void Backspace() {
			if (!Editing || _caret == 0)
				return;

			ResetCycle();

			_line.Remove(_caret - 1, 1);
			_caret--;
			Redraw();
		}

		public void Delete() {
			if (!Editing || _caret >= _line.Length)
				return;

			ResetCycle();

			_line.Remove(_caret, 1);
			Redraw();
		}

		public void MoveCaret(int delta) {
			if (!Editing)
				return;

			if (delta > 0 && _caret == _line.Length && AcceptSuggestion())
				return;

			_caret = Mathf.Clamp(_caret + delta, 0, _line.Length);
			Redraw();
		}

		public void MoveHome() {
			if (!Editing)
				return;

			_caret = 0;
			Redraw();
		}

		public void MoveEnd() {
			if (!Editing)
				return;

			if (AcceptSuggestion())
				return;

			_caret = _line.Length;
			Redraw();
		}

		/// <summary>
		/// The placeholder shown after the line: the first entry the line is the beginning of, so what is about
		/// to be completed is readable before pressing Tab.
		/// </summary>
		private void UpdateSuggestion() {
			_suggestion = string.Empty;

			if (!Editing || _caret != _line.Length)
				return;

			var line = _line.ToString();

			if (line.Length == 0)
				return;

			foreach (var match in Matches(line)) {
				if (match.Length <= line.Length)
					continue;

				var suffix = match.Substring(line.Length);

				if (string.IsNullOrWhiteSpace(suffix))
					continue;

				_suggestion = suffix;
				return;
			}
		}

		/// <summary>Right or End at the end of the line: the placeholder becomes the line.</summary>
		public bool AcceptSuggestion() {
			if (!Editing || _suggestion.Length == 0)
				return false;

			_line.Append(_suggestion);
			_caret = _line.Length;
			_suggestion = string.Empty;

			ResetCycle();
			Redraw();

			return true;
		}

		/// <summary>
		/// Caret under a click: only the first line of the prompt is addressed, and a click past its end puts
		/// the caret after the line (where the shell would draw it anyway).
		/// </summary>
		public void PlaceCaret(int row, int column) {
			if (!Editing || row != _promptRow)
				return;

			_caret = Mathf.Clamp(column - _promptColumn - PromptText.Length, 0, _line.Length);
			Redraw();
		}

		/// <summary>Ctrl+W: drops the word left of the caret.</summary>
		public void DeleteWord() {
			if (!Editing || _caret == 0)
				return;

			ResetCycle();

			var index = _caret;

			while (index > 0 && _line[index - 1] == ' ')
				index--;

			while (index > 0 && _line[index - 1] != ' ')
				index--;

			_line.Remove(index, _caret - index);
			_caret = index;
			Redraw();
		}

		/// <summary>Ctrl+U: drops everything left of the caret.</summary>
		public void KillLine() {
			if (!Editing)
				return;

			ResetCycle();

			_line.Remove(0, _caret);
			_caret = 0;
			Redraw();
		}

		/// <summary>Ctrl+K: drops everything from the caret to the end.</summary>
		public void KillToEnd() {
			if (!Editing)
				return;

			ResetCycle();

			_line.Remove(_caret, _line.Length - _caret);
			Redraw();
		}

		/// <summary>Ctrl+C: the line is dropped and the shell takes a new prompt.</summary>
		public void Cancel() {
			if (!Editing)
				return;

			Redraw(false);

			_emulator.Feed("^C");
			Prompt();
		}

		/// <summary>Ctrl+L and the <c>clear</c> command: the screen is emptied, the line stays.</summary>
		public void ClearScreen() {
			_emulator.Clear();

			if (_promptRow < 0)
				return;

			_promptRow    = 0;
			_promptColumn = 0;
			Redraw();
		}

		public void RecallHistory(bool previous) {
			var history = LoadHistory();

			if (history.Count == 0)
				return;

			ResetCycle();

			if (_historyIndex < 0) {
				_historyIndex = history.Count;
				_draft        = _line.ToString();
			}

			_historyIndex = Mathf.Clamp(_historyIndex, 0, history.Count);

			if (previous) {
				if (_historyIndex <= 0)
					return;

				_historyIndex--;
				SetLine(history[_historyIndex]);
				return;
			}

			if (_historyIndex >= history.Count)
				return;

			_historyIndex++;
			SetLine(_historyIndex < history.Count ? history[_historyIndex] : _draft);
		}

		/// <summary>
		/// Tab, the way zsh completes: the first press extends the line to what every candidate begins with,
		/// the next one lists them under the prompt and starts a menu, and every further press walks that
		/// menu (<paramref name="forward"/> false walks it backwards, for Shift+Tab).
		/// </summary>
		public void Complete(bool forward = true) {
			if (!Editing)
				return;

			var line = _line.ToString();

			if (line.Length == 0)
				return;

			if (_cycleIndex >= 0 && _cycleIndex < _cycle.Length && _cycle[_cycleIndex] == line) {
				_cycleIndex = (_cycleIndex + (forward ? 1 : _cycle.Length - 1)) % _cycle.Length;
				SetLine(_cycle[_cycleIndex]);
				return;
			}

			ResetCycle();

			var matches = Matches(line);

			if (matches.Length == 0)
				return;

			if (matches.Length == 1) {
				SetLine(matches[0]);
				return;
			}

			var shared = CommonPrefix(matches);

			if (shared.Length > line.Length) {
				SetLine(shared);
				_cycle = matches;
				return;
			}

			ListMatches(matches, line);

			_cycle      = matches;
			_cycleIndex = 0;
			SetLine(matches[0]);
		}

		/// <summary>Entries the line is the beginning of, sorted like a shell lists them.</summary>
		private string[] Matches(string line) {
			var suggestions = Main.Instance.AutoComplete(line, _context);

			if (suggestions == null || suggestions.Length == 0)
				return Array.Empty<string>();

			var matches = new List<string>(suggestions.Length);

			foreach (var suggestion in suggestions) {
				if (string.IsNullOrEmpty(suggestion) || suggestion.Length <= line.Length)
					continue;

				if (!suggestion.StartsWith(line, StringComparison.OrdinalIgnoreCase))
					continue;

				if (!matches.Contains(suggestion))
					matches.Add(suggestion);
			}

			matches.Sort(StringComparer.OrdinalIgnoreCase);

			return matches.ToArray();
		}

		/// <summary>Longest beginning every candidate shares, an empty string when they share nothing.</summary>
		private static string CommonPrefix(IReadOnlyList<string> matches) {
			var shared = matches[0];

			for (var index = 1; index < matches.Count; index++)
				shared = SharedPrefix(shared, matches[index]);

			return shared;
		}

		private static string SharedPrefix(string left, string right) {
			var length = Mathf.Min(left.Length, right.Length);
			var index  = 0;

			while (index < length && char.ToLowerInvariant(left[index]) == char.ToLowerInvariant(right[index]))
				index++;

			return left.Substring(0, index);
		}

		/// <summary>
		/// Prints the candidates in columns under the prompt, then takes a fresh prompt below them: what zsh
		/// does when a completion is ambiguous. The part of the line already typed before the word being
		/// completed is left out, so the command is not repeated in front of every entry.
		/// </summary>
		private void ListMatches(IReadOnlyList<string> matches, string line) {
			_promptRow = -1;

			var columns = Mathf.Max(1, _emulator.Buffer.Columns);
			var typed   = line.LastIndexOf(' ') + 1;
			var names   = new string[matches.Count];
			var widest  = 0;

			for (var index = 0; index < matches.Count; index++) {
				var name = matches[index].Length > typed
					? matches[index].Substring(typed)
					: matches[index];

				names[index] = name.Length > 0
					? name
					: matches[index];
				widest       = Mathf.Max(widest, names[index].Length);
			}

			var cell   = Mathf.Clamp(widest + 2, 1, columns);
			var perRow = Mathf.Max(1, columns / cell);

			_emulator.Feed("\n");

			for (var index = 0; index < names.Length; index++) {
				if (index > 0 && index % perRow == 0)
					_emulator.Feed("\n");

				_emulator.Feed(index % perRow == perRow - 1 ? names[index] : names[index].PadRight(cell));
			}

			_emulator.Feed("\n");

			_promptRow    = _emulator.Buffer.CursorRow;
			_promptColumn = 0;
			Redraw();
		}

		private void ResetCycle() {
			_cycle      = Array.Empty<string>();
			_cycleIndex = -1;
		}

		#endregion

		#region Redraw

		/// <summary>
		/// Rewrites the prompt and the line from the cell the prompt started on, then puts the cursor under
		/// the caret: the whole area under the prompt is blanked first, so an edit never leaves a glyph behind.
		/// <paramref name="suggestion"/> false drops the placeholder instead of computing it.
		/// </summary>
		public void Redraw(bool suggestion = true) {
			if (_promptRow < 0)
				return;

			if (suggestion)
				UpdateSuggestion();
			else
				_suggestion = string.Empty;

			var buffer = _emulator.Buffer;
			var scrolls = _emulator.ScrollCount;
			var caretRow = -1;
			var caretColumn = -1;

			buffer.SetCursor(_promptColumn, _promptRow);
			buffer.EraseInDisplay(0);

			foreach (var glyph in PromptText)
				buffer.Put(glyph);

			for (var index = 0; index <= _line.Length; index++) {
				if (index == _caret) {
					caretRow    = buffer.CursorRow;
					caretColumn = buffer.CursorColumn;
				}

				if (index == _line.Length)
					break;

				buffer.Put(_line[index]);
			}

			if (_suggestion.Length > 0) {
				var fore = buffer.Fore;

				buffer.Fore = Color32.Lerp(_emulator.DefaultFore, _emulator.DefaultBack, 0.55f);

				foreach (var glyph in _suggestion)
					buffer.Put(glyph);

				buffer.Fore = fore;
			}

			var scrolled = _emulator.ScrollCount - scrolls;

			if (scrolled > 0) {
				_promptRow = Mathf.Max(0, _promptRow - scrolled);
				caretRow   = Mathf.Max(0, caretRow - scrolled);
			}

			buffer.SetCursor(caretColumn, caretRow);
		}

		#endregion

		#region Execution

		public void Submit()
			=> SubmitAsync().Forget();

		private async UniTaskVoid SubmitAsync() {
			if (Busy || _promptRow < 0)
				return;

			var command = _line.ToString().Trim();
			var buffer = _emulator.Buffer;

			Redraw(false);

			Busy       = true;
			_promptRow = -1;

			buffer.CarriageReturn();
			buffer.NewLine();

			if (command.Length > 0) {
				AddToHistory(command);
				await RunAsync(command);
			}

			Busy = false;
			Prompt();
		}

		private async UniTask RunAsync(string command) {
			var substituted = SubstituteVariables(command);

			try {
				if (await Main.Instance.Execute(substituted.Trim(), _context))
					Logger.LogDebug($"Command executed: {command} => {substituted}");
				else {
					Print(LanguageManager.Get("terminal.command.not_found"));
					Print("\n");

					Logger.LogWarning($"Command execution failed: {command} => {substituted}");
				}
			} catch (Exception exception) {
				Logger.LogError(exception);
			}
		}

		private void Print(string text)
			=> _emulator.Feed(text);

		private static readonly Regex Variable = new(@"\$(\w+)", RegexOptions.Compiled);

		private string SubstituteVariables(string command)
			=> Variable.Replace(
				command,
				match => {
					var value = _context?.GetEnvironment<object>(match.Groups[1].Value);

					return value?.ToString() ?? match.Value;
				}
			);

		#endregion

		#region History

		/// <summary>
		/// The history is read from its file on every walk: the <c>history</c> command only has the context of
		/// the commands in hand, so there is nothing cached to invalidate when the file is cleared.
		/// </summary>
		private static List<string> LoadHistory() {
			try {
				return CommandHistory.Load();
			} catch (Exception exception) {
				Logger.LogWarning(new Exception("The history of the terminal could not be read.", exception));

				return new List<string>();
			}
		}

		private void AddToHistory(string command) {
			var history = LoadHistory();

			if (history.Count > 0 && history[^1] == command)
				return;

			try {
				CommandHistory.Append(command);
			} catch (Exception exception) {
				Logger.LogWarning(new Exception("The history of the terminal could not be written.", exception));
			}
		}

		private void ResetHistoryIndex()
			=> _historyIndex = -1;

		#endregion
	}
}
