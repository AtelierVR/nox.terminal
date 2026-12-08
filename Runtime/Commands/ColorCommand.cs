using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.Terminal.Runtime;
using UnityEngine;

namespace Nox.Terminal.Commands {
	/// <summary>
	/// <c>color</c> of the terminal: with no argument it tells the colours in use, one argument sets the
	/// characters, <c>fg</c> / <c>bg</c> choose which one is set, <c>reset</c> gives the theme back. The colours
	/// live in the <c>FG</c> and <c>BG</c> variables of the terminal, so <c>setenv</c> does the same.
	/// </summary>
	public class ColorCommand : ICommand, IHelper {
		public const string FOREGROUND_VARIABLE = "FG";
		public const string BACKGROUND_VARIABLE = "BG";

		public string GetName()
			=> "color";

		public string GetDescription()
			=> LanguageManager.Get($"terminal.command.{GetName()}.description");

		public string GetShort()
			=> LanguageManager.Get($"terminal.command.{GetName()}.short");

		public string GetUsage()
			=> $"{CommandWithPrefix} [foreground] [background] | {CommandWithPrefix} fg|bg <color> | {CommandWithPrefix} reset";

		private string CommandWithPrefix
			=> GetName();

		/// <summary>Words the command accepts, the colours being offered wherever an argument is expected.</summary>
		private static readonly string[] _keywords = { "reset", "fg ", "bg " };

		/// <summary>
		/// Completion of the command, argument by argument: the keywords while the first word is typed, then
		/// only the colours, so <c>color bg</c> never proposes itself again.
		/// </summary>
		public string[] AutoComplete(string input, IContext context = null) {
			if (string.IsNullOrEmpty(input) || !input.StartsWith(CommandWithPrefix, StringComparison.OrdinalIgnoreCase))
				return Array.Empty<string>();

			var endsWithSpace = input.EndsWith(" ");
			var parts         = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);

			if (parts.Length <= 1)
				return endsWithSpace || parts.Length == 0
					? Candidates(CommandWithPrefix + " ", Names(_keywords, TerminalColors.Names), input)
					: new[] { CommandWithPrefix };

			if (parts.Length == 2 && !endsWithSpace)
				return Candidates(CommandWithPrefix + " ", Names(_keywords, TerminalColors.Names), input);

			if (parts[1].Equals("reset", StringComparison.OrdinalIgnoreCase))
				return Array.Empty<string>();

			return Candidates($"{CommandWithPrefix} {parts[1]} ", TerminalColors.Names, input);
		}

		private static string[] Names(string[] first, string[] second) {
			var names = new string[first.Length + second.Length];

			first.CopyTo(names, 0);
			second.CopyTo(names, first.Length);

			return names;
		}

		private static string[] Candidates(string head, string[] names, string input) {
			var candidates = new List<string>(names.Length);

			foreach (var name in names) {
				var candidate = head + name;

				if (candidate.Length > input.Length && candidate.StartsWith(input, StringComparison.OrdinalIgnoreCase))
					candidates.Add(candidate);
			}

			return candidates.ToArray();
		}

		public UniTask<bool> Execute(string input, IContext context = null)
			=> UniTask.FromResult(ExecuteInternal(input, context));

		private bool ExecuteInternal(string input, IContext context = null) {
			if (string.IsNullOrWhiteSpace(input) || context == null)
				return false;

			var parts = input.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

			if (!parts[0].Equals(CommandWithPrefix, StringComparison.OrdinalIgnoreCase))
				return false;

			if (parts.Length == 1) {
				context.PrintLn(
					LanguageManager.Get("terminal.command.color.current",
					                     new object[] { Variable(context, FOREGROUND_VARIABLE), Variable(context, BACKGROUND_VARIABLE) })
				);

				return true;
			}

			if (parts[1].Equals("reset", StringComparison.OrdinalIgnoreCase)) {
				context.SetEnvironment(FOREGROUND_VARIABLE, null);
				context.SetEnvironment(BACKGROUND_VARIABLE, null);
				context.PrintLn(LanguageManager.Get("terminal.command.color.reset"));

				return true;
			}

			var foreground = parts[1].Equals("fg", StringComparison.OrdinalIgnoreCase)
				|| parts[1].Equals("foreground", StringComparison.OrdinalIgnoreCase);
			var background = parts[1].Equals("bg", StringComparison.OrdinalIgnoreCase)
				|| parts[1].Equals("background", StringComparison.OrdinalIgnoreCase);

			if (foreground || background) {
				if (parts.Length < 3) {
					PrintUsage(context);
					return true;
				}

				if (!TerminalColors.TryParse(parts[2], out var color)) {
					context.PrintLn(LanguageManager.Get("terminal.command.color.invalid", new object[] { parts[2] }));
					return true;
				}

				context.SetEnvironment(foreground ? FOREGROUND_VARIABLE : BACKGROUND_VARIABLE, TerminalColors.ToHex(color));
			} else {
				if (!TerminalColors.TryParse(parts[1], out var color)) {
					context.PrintLn(LanguageManager.Get("terminal.command.color.invalid", new object[] { parts[1] }));
					return true;
				}

				context.SetEnvironment(FOREGROUND_VARIABLE, TerminalColors.ToHex(color));

				if (parts.Length > 2) {
					if (!TerminalColors.TryParse(parts[2], out var back))
						context.PrintLn(LanguageManager.Get("terminal.command.color.invalid", new object[] { parts[2] }));
					else
						context.SetEnvironment(BACKGROUND_VARIABLE, TerminalColors.ToHex(back));
				}
			}

			context.PrintLn(
				LanguageManager.Get("terminal.command.color.set",
				                     new object[] { Variable(context, FOREGROUND_VARIABLE), Variable(context, BACKGROUND_VARIABLE) })
			);

			return true;
		}

		private static string Variable(IContext context, string key)
			=> context.GetEnvironment<object>(key)?.ToString() ?? "-";

		private void PrintUsage(IContext context)
			=> context.PrintLn(LanguageManager.Get("terminal.command.color.usage", new object[] { GetUsage() }));
	}
}
