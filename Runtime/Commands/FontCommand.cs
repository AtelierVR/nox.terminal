using System;
using System.Globalization;
using Cysharp.Threading.Tasks;
using Nox.CCK.Language;
using Nox.Terminal.Runtime;

namespace Nox.Terminal.Commands {
	/// <summary>
	/// <c>font</c> of the terminal: the size of a character of the grid, which decides how many columns and rows
	/// fit in the console. <c>font +</c> and <c>font -</c> walk it by a step. The size lives in the <c>FONT</c>
	/// variable of the terminal, so <c>setenv FONT 16</c> does the same.
	/// </summary>
	public class FontCommand : ICommand, IHelper {
		public const string VARIABLE = "FONT";

		public const float MIN_SIZE = 8f;
		public const float MAX_SIZE = 40f;

		private const float STEP = 2f;
		private const float FALLBACK_SIZE = 20f;

		public string GetName()
			=> "font";

		public string GetDescription()
			=> LanguageManager.Get($"terminal.command.{GetName()}.description");

		public string GetShort()
			=> LanguageManager.Get($"terminal.command.{GetName()}.short");

		public string GetUsage()
			=> $"{CommandWithPrefix} <{MIN_SIZE}-{MAX_SIZE}> | {CommandWithPrefix} +|- | {CommandWithPrefix} reset";

		private string CommandWithPrefix
			=> GetName();

		public string[] AutoComplete(string input, IContext context = null)
			=> CommandWithPrefix.StartsWith(input.Trim(), StringComparison.OrdinalIgnoreCase)
				? new[] { CommandWithPrefix, $"{CommandWithPrefix} +", $"{CommandWithPrefix} -", $"{CommandWithPrefix} reset" }
				: Array.Empty<string>();

		public UniTask<bool> Execute(string input, IContext context = null)
			=> UniTask.FromResult(ExecuteInternal(input, context));

		private bool ExecuteInternal(string input, IContext context = null) {
			if (string.IsNullOrWhiteSpace(input) || context == null)
				return false;

			var parts = input.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);

			if (!parts[0].Equals(CommandWithPrefix, StringComparison.OrdinalIgnoreCase))
				return false;

			var current = Size(context, FALLBACK_SIZE);

			if (parts.Length == 1) {
				context.PrintLn(LanguageManager.Get(
					"terminal.command.font.current",
					new object[] { Format(current)
				}));
				return true;
			}

			var value = parts[1];

			if (value.Equals("reset", StringComparison.OrdinalIgnoreCase)) {
				context.SetEnvironment(VARIABLE, null);
				context.PrintLn(LanguageManager.Get(
					"terminal.command.font.set",
					new object[] { Format(Size(context, 0f))
				}));
				return true;
			}

			float size;

			switch (value) {
				case "+":
					size = current + STEP;
					break;
				case "-":
					size = current - STEP;
					break;
				default:
					if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out size)) {
						context.PrintLn(LanguageManager.Get(
							"terminal.command.font.invalid",
							new object[] { value, Format(MIN_SIZE), Format(MAX_SIZE)
						}));
						return true;
					}

					break;
			}

			if (size < MIN_SIZE || size > MAX_SIZE) {
				context.PrintLn(LanguageManager.Get(
					"terminal.command.font.invalid",
					new object[] { value, Format(MIN_SIZE), Format(MAX_SIZE)
				}));
				return true;
			}

			context.SetEnvironment(VARIABLE, size);
			context.PrintLn(LanguageManager.Get("terminal.command.font.set", new object[] { Format(Size(context, FALLBACK_SIZE)) }));

			return true;
		}

		private static float Size(IContext context, float fallback) {
			var value = context.GetEnvironment<object>(VARIABLE)?.ToString();

			return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size)
				? size
				: fallback;
		}

		private static string Format(float size)
			=> size.ToString("0.#", CultureInfo.InvariantCulture);
	}
}
