using System;
using Cysharp.Threading.Tasks;
using Nox.CCK.Mods.Cores;
using Nox.CCK.Mods.Events;
using Nox.CCK.Mods.Initializers;
using Nox.CCK.Utils;
using Nox.Terminal.Runtime;
using Nox.UI;
using Nox.UI.Declarative;
using Nox.Terminal.Widgets;

namespace Nox.Terminal.Clients {
	public class Client : IClientModInitializer {
		internal static IUiAPI UiAPI
			=> Main.Instance.CoreAPI.ModAPI
				.GetMod("ui")
				.GetInstance<IUiAPI>();

		public static T GetAsset<T>(ResourceIdentifier path) where T : UnityEngine.Object
			=> Instance.CoreAPI.AssetAPI.GetAsset<T>(path);

		public static UniTask<T> GetAssetAsync<T>(ResourceIdentifier path) where T : UnityEngine.Object
			=> Main.Instance.CoreAPI.AssetAPI.GetAssetAsync<T>(path);

		private EventSubscription[] _events = Array.Empty<EventSubscription>();

		internal static Client Instance;
		internal IClientModCoreAPI CoreAPI;

		private uint[] _documents = Array.Empty<uint>();

		public void OnInitializeClient(IClientModCoreAPI api) {
			Instance = this;
			CoreAPI = api;
		}

		public void OnPostInitializeClient() {
			var documents = UiAPI?.Documents;
			if (documents == null)
				return;

			_documents = new[] {
				documents.Register(new DocumentGenerator(TerminalDocument.Create)),
				documents.Register(TerminalWidget.Generator())
			};
		}

		public void OnDisposeClient() {
			foreach (var document in _documents)
				UiAPI?.Documents?.Unregister(document);

			foreach (var e in _events)
				CoreAPI.EventAPI.Unsubscribe(e);
			_events = Array.Empty<EventSubscription>();
			CoreAPI = null;
			Instance = null;
		}
	}
}
