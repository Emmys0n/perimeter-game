using System;
using UnityEngine;

namespace Perimeter
{
    [RequireComponent(typeof(PrototypeScreen), typeof(WebProbe))]
    public sealed class PrototypeBootstrap : MonoBehaviour
    {
        private void Awake()
        {
            var boards = new UnityBoardCatalog();
            var skins = new UnityBoardSkinCatalog();
#if UNITY_WEBGL && !UNITY_EDITOR
            if (new Uri(Application.absoluteURL).Query != "?prototype=1")
            {
                var api = new UnityLobbyApi(Application.absoluteURL);
                gameObject.AddComponent<LobbyScreen>().Initialize(new LobbyController(api, api), new RoomController(api), boards, skins,
                    api, new UnityMatchCosmeticCatalog());
                return;
            }
#endif
            GetComponent<PrototypeScreen>().Initialize(boards, skins, GetComponent<WebProbe>());
        }
    }
}
