using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// 화면에 보이는 전차 이름 (엑스레이 피격 분석 등). 오브젝트 이름("T-34-85 New", "IS-2 1944 (1)", "(Clone)")을 그대로 쓰지 않고 통일.
/// </summary>
public static class TankNames
{
    public static string Display(Transform tank)
    {
        if (tank == null) return "";
        if (tank.GetComponentInChildren<PlayerCrewManager>(true) != null) return "Tiger I";
        return Display(tank.name);
    }

    public static string Display(string objName)
    {
        string n = objName ?? "";
        if (n.Contains("IS-2") || n.Contains("IS_2")) return "IS-2(1944)";
        if (n.Contains("T-34-85") || n.Contains("T34-85") || n.Contains("T_34_85")) return "T-34-85";
        if (n.Contains("T-34") || n.Contains("T34") || n.Contains("T_34")) return "T-34-76";
        if (n.Contains("Tiger")) return "Tiger I";
        // 그 밖: (Clone)·(1)·New 같은 꼬리표만 떼어 냄
        n = Regex.Replace(n, @"\(Clone\)|\(\d+\)|\bNew\b", "");
        return n.Trim();
    }
}
