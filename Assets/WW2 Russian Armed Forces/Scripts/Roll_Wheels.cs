using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 다른 에셋 팩(WW2 Armed Forces Demo)에 같은 이름의 클래스가 있어 이름 충돌 방지용 네임스페이스
namespace WW2RussianArmedForces
{
    public class Roll_Wheels : MonoBehaviour {

    	// Speed value
    	public float rotationSpeed;
	
    	void Update () {

    		// Apply rotation to each child object
    		for (int i = 0; i < transform.childCount; i++)
    		{
    			// Calculate rotation based on wheel diameter and speed value
    			float wheelSize = transform.GetChild(i).GetComponent<MeshFilter>().mesh.bounds.size.y;
    			float rotationAngle = rotationSpeed / wheelSize;

    			//Apply rotation
    			transform.GetChild(i).transform.Rotate(rotationAngle, 0, 0, Space.Self);
    		}

    	}
    }

}
