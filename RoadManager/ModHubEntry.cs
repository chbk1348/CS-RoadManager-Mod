// 모드 허브 연결 계약 v1. 원본: CS-YukiModBox/contract/ModHubEntry.cs — 고치면 원본도 같이.
// 허브(ModHub.dll)가 이 모드 어셈블리에서 이름 'ModHubEntry'(전역 이름공간)로 찾아 리플렉션으로 부름. 정적 멤버 · 기본 형만.
public static class ModHubEntry
{
    /// <summary>계약 판.</summary>
    public const int ContractVersion = 1;

    /// <summary>바뀌지 않는 키(어셈블리 이름과 같게).</summary>
    public static string Id => "CS-RoadManager-Mod";

    public static string Name => "Road Manager";

    /// <summary>아이콘 SVG path(24 viewBox).</summary>
    public static string Icon => "M12 21V4M5 6h11l3 3-3 3H5zM8 21h8";

    public static string Accent => "Teal";

    /// <summary>도시를 불러와 본체가 붙음.</summary>
    public static bool Ready => RoadManager.Host.Alive;

    public static bool IsOpen => Ready && RoadManager.Signs.Editor.Open;

    public static void Toggle()
    {
        if (Ready) RoadManager.Signs.Editor.Toggle();
    }

    /// <summary>안내판을 놓는 동안 허브 단추를 숨김.</summary>
    public static bool HideHub => IsOpen;

    public static bool HubLinked => true;

    /// <summary>자기 단추가 없어 허브가 여는 유일한 길.</summary>
    public static bool HubOwnsLauncher = true;
}
