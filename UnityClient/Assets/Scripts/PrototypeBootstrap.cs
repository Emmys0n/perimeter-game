using UnityEngine;

namespace Perimeter
{
    [RequireComponent(typeof(PrototypeScreen), typeof(WebProbe))]
    public sealed class PrototypeBootstrap : MonoBehaviour
    {
        private void Awake()
        {
            GetComponent<PrototypeScreen>().Initialize(new UnityBoardCatalog(), GetComponent<WebProbe>());
        }
    }
}
