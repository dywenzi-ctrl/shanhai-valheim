using UnityEngine;

namespace ShanHai.UnityRuntime
{
    internal sealed class MineableRock : MonoBehaviour
    {
        private int _hitsLeft = 2;
        public System.Action OnDepleted;

        public bool Hit()
        {
            if (--_hitsLeft != 0) return false;
            gameObject.SetActive(false);
            OnDepleted?.Invoke();
            Destroy(gameObject);
            return true;
        }
    }
}
