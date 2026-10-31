using UnityEngine;
using UnityEngine.UI;

namespace AuscultaVR.UI
{
    /// <summary>Names the position being listened to. Never shows the sound's label.</summary>
    public sealed class ContactLabel : MonoBehaviour
    {
        [SerializeField] Text text;

        public string Current => text != null ? text.text : "";

        public void Show(string message)
        {
            if (text != null) text.text = message;
        }

        public void Clear() => Show("");

        internal void Configure(Text label) => text = label;
    }
}
