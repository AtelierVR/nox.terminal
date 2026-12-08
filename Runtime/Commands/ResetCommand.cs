using System;
using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.Terminal.Runtime;

namespace Nox.Terminal.Commands {
	/// <summary>
	/// <c>reset</c> of the terminal: the screen and the scrollback are emptied, and the colours and the size of
	/// the grid go back to what the theme gives — the <c>FG</c>, <c>BG</c> and <c>FONT</c> variables are dropped,
	/// which is all the terminal needs to take its defaults again.
	/// </summary>
	public class ResetCommand : ICommand, IHelper {
		public string GetName()
			=> "reset";

		public string GetDescription()
			=> LanguageManager.Get($"terminal.command.{GetName()}.description");

		public string GetShort()
			=> LanguageManager.Get($"terminal.command.{GetName()}.short");

		public string GetUsage()
			=> CommandWithPrefix;

		private string CommandWithPrefix
			=> GetName();

		public string[] AutoComplete(string input, IContext context = null)
			=> CommandWithPrefix.StartsWith(input.Trim(), StringComparison.OrdinalIgnoreCase)
				? new[] { CommandWithPrefix }
				: Array.Empty<string>();

		public UniTask<bool> Execute(string input, IContext context = null)
			=> UniTask.FromResult(ExecuteInternal(input, context));

		private bool ExecuteInternal(string input, IContext context = null) {
			if (string.IsNullOrWhiteSpace(input) || context == null)
				return false;

			if (!input.Trim().Equals(CommandWithPrefix, StringComparison.OrdinalIgnoreCase))
				return false;

			context.SetEnvironment(ColorCommand.FOREGROUND_VARIABLE, null);
			context.SetEnvironment(ColorCommand.BACKGROUND_VARIABLE, null);
			context.SetEnvironment(FontCommand.VARIABLE, null);

			context.Clear();
			context.PrintLn(LanguageManager.Get("terminal.command.reset.done"));

			return true;
		}
	}
}
