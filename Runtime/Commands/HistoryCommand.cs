using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.Terminal.Runtime;

namespace Nox.Terminal.Commands {
	/// <summary>
	/// <c>history</c> of the commands typed in this terminal: the last entries, or <c>clear</c> to drop the file
	/// the terminal shares between sessions. The shell reads that file on every walk of the history, so
	/// clearing it is enough.
	/// </summary>
	public class HistoryCommand : ICommand, IHelper {
		private const int DEFAULT_LINES = 20;

		public string GetName()
			=> "history";

		public string GetDescription()
			=> LanguageManager.Get($"terminal.command.{GetName()}.description");

		public string GetShort()
			=> LanguageManager.Get($"terminal.command.{GetName()}.short");

		public string GetUsage()
			=> $"{CommandWithPrefix} [count] | {CommandWithPrefix} clear";

		private string CommandWithPrefix
			=> GetName();

		public string[] AutoComplete(string input, IContext context = null)
			=> CommandWithPrefix.StartsWith(input.Trim(), StringComparison.OrdinalIgnoreCase)
				? new[] { CommandWithPrefix, $"{CommandWithPrefix} clear" }
				: Array.Empty<string>();

		public UniTask<bool> Execute(string input, IContext context = null)
			=> UniTask.FromResult(ExecuteInternal(input, context));

		private bool ExecuteInternal(string input, IContext context = null) {
			if (string.IsNullOrWhiteSpace(input) || context == null)
				return false;

			var parts = input.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

			if (!parts[0].Equals(CommandWithPrefix, StringComparison.OrdinalIgnoreCase))
				return false;

			if (parts.Length > 1 && parts[1].Equals("clear", StringComparison.OrdinalIgnoreCase)) {
				CommandHistory.Clear();
				context.PrintLn(LanguageManager.Get("terminal.command.history.cleared"));

				return true;
			}

			var count = DEFAULT_LINES;

			if (parts.Length > 1 && !int.TryParse(parts[1], out count)) {
				context.PrintLn(LanguageManager.Get("terminal.command.history.usage", new object[] { GetUsage() }));
				return true;
			}

			List<string> entries = CommandHistory.Load();

			if (entries.Count == 0) {
				context.PrintLn(LanguageManager.Get("terminal.command.history.empty"));
				return true;
			}

			var start = Math.Max(0, entries.Count - Math.Max(1, count));

			for (var index = start; index < entries.Count; index++)
				context.PrintLn($" {index + 1,4}  {entries[index]}");

			return true;
		}
	}
}
