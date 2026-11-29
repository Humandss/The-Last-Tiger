using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 다른 에셋 팩(WW2 Armed Forces Demo)에 같은 이름의 클래스가 있어 이름 충돌 방지용 네임스페이스
namespace WW2RussianArmedForces
{
    public class Scroll_Track : MonoBehaviour {

        [SerializeField]
        private float scrollSpeed = 0.05f;

        private float offset = 0.0f;
        private Renderer r;

        void Start()
        {
            r = GetComponent<Renderer>();
        }

        void Update()
        {
            offset = (offset + Time.deltaTime * scrollSpeed) % 1f;
            r.material.SetTextureOffset("_MainTex", new Vector2(offset, 0f));
        }
    }

}
