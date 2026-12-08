using Nox.Terminal.Clients;
using Nox.UI.Declarative;
using Nox.UI.Widgets;
using UnityEngine;

namespace Nox.Terminal.Widgets {
	public class TerminalWidget : IWidgetDocument {
		public static string GetDefaultPath()
			=> "terminal";

		public static IWidgetGenerator Generator()
			=> new WidgetGenerator(context => new TerminalWidget(context));

		private readonly Nox.UI.Declarative.IContext _context;

		public TerminalWidget(Nox.UI.Declarative.IContext context)
			=> _context = context;

		public string Path
			=> GetDefaultPath();

		public Vector2Int Size
			=> Vector2Int.one;

		public int Priority
			=> 70;

		public INode Root
			=> UiWidgetCard.Action("icons/terminal.png", OnClick);

		private void OnClick()
			=> _context?.Tab?.Navigate(TerminalDocument.GetStaticKey());
	}
}
