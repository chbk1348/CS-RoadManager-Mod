using System;
using System.IO;
using System.Xml.Serialization;
using ColossalFramework.IO;
using CSModernUX;
using ICities;
using UnityEngine;

namespace RoadManager
{
    /// <summary>모드 진입. 화면 이름 'Road Manager'. Harmony 를 쓰지 않음(도로 소품이 가리키는 모델만 바꿈).</summary>
    public sealed class Mod : CSModernModBase, IUserMod
    {
        public const string Version = "1.0";

        public override string BaseName => "Road Manager";

        /// <summary>output_log.txt 머리.</summary>
        public override string LogName => "[RoadManager]";

        public override string HarmonyID => "chbk1348.roadmanager";

        public override bool Patched => true;

        public string Description => "도로의 신호등과 보행등을 실물 치수로 새로 만든 일본형 · 한국형 LED 신호등으로 바꾸고, 국도와 고속도로 안내판을 직접 세워요.";

        public override CSModernRelease[] Releases => Changelog;

        static readonly CSModernRelease[] Changelog =
        {
            new(Version, "2026-12-28",
                "[신규] 국도 안내판(한국 방향 예고 · 일본 방향 안내판): 지명 · 로마자 · 노선 번호를 직접 적어 길 가장자리에 세워요",
                "[신규] 고속도로 안내판(한국 차로 지정 · 출구점, 일본 갈림목): 문형이 길 폭과 차로 수에 맞게 서요",
                "[신규] 입력칸을 누르면 판에서 고치는 곳을 짚어 줘요. 교차로까지 거리는 도로를 따라 재요",
                "[신규] 일본형 LED 신호등: 얇은 가로형 차량등(청 · 황 · 적), 보행등, 누름단추",
                "[신규] 한국형 LED 신호등: 챙 달린 가로형 4색등(적 · 황 · 좌회전 · 녹), 남은 시간 표시가 붙은 보행등, 누름단추",
                "[신규] 설정에서 나라를 바꾸면 도시에 바로 보여요"),
        };

        public override void LoadSettings() => Setting.Load();

        public override void SaveSettings() => Setting.Save();

        public void OnEnabled()
        {
            CSModernLog.Name = LogName;
            LoadSettings();
            CSModernTheme.Use(true);
            CSModernLog.Info($"{VersionText} 켜짐 · CSModernUX {UXVersion}");
        }

        public void OnDisabled()
        {
            CSModernOptionsHost<OptionsPanel>.Unhook();
            Signals.Restore();
        }

        public void OnSettingsUI(UIHelperBase helper) => CSModernOptionsHost<OptionsPanel>.Setup(helper);
    }

    /// <summary>모드 설정(RoadManager.xml, 게임 사용자 폴더).</summary>
    [XmlRoot("RoadManager")]
    public sealed class Setting : CSModernSettingsXml
    {
        static string FilePath => Path.Combine(DataLocation.localApplicationData, "RoadManager.xml");

        public static Setting Current { get; private set; } = new();

        /// <summary>한국형(아니면 일본형).</summary>
        public bool Korean;

        public static void Load() => Current = Load<Setting>(FilePath);

        public static void Save() => Save(FilePath, Current);
    }

    public sealed class OptionsPanel : CSModernOptionsPanel
    {
        protected override string LogoIcon => "M9 2h6a3 3 0 0 1 3 3v14a3 3 0 0 1-3 3H9a3 3 0 0 1-3-3V5a3 3 0 0 1 3-3zM12 5v2M12 11v2M12 17v2";

        protected override void Build()
        {
            var look = AddPage("일반").Section("신호등 모양", "도로의 신호등과 보행등이 모두 바뀌어요");
            look.Steps("나라", "일본형은 얇은 3색등, 한국형은 챙 달린 4색등이에요. 한국형의 좌회전 화살표는 녹색등과 함께 켜져요.", new[] { "일본", "한국" }, () => Setting.Current.Korean ? 1 : 0, i =>
            {
                Setting.Current.Korean = i == 1;
                Setting.Save();
                Signals.Restyle();
            });
        }
    }

    /// <summary>도시를 불러오고 내릴 때.</summary>
    public sealed class Loading : LoadingExtensionBase
    {
        GameObject host;

        public override void OnLevelLoaded(LoadMode mode)
        {
            if (mode is not (LoadMode.NewGame or LoadMode.LoadGame or LoadMode.NewGameFromScenario)) return;
            host = new GameObject("RoadManager");
            host.AddComponent<Host>();
        }

        public override void OnLevelUnloading()
        {
            if (host != null) UnityEngine.Object.Destroy(host);
            host = null;
            Signs.Editor.Reset();
            Signs.World.Reset();
            Signs.SignSave.Clear();
            Signals.Restore();
        }
    }

    /// <summary>다른 모드가 도로를 다 고친 뒤(첫 프레임)에 바꾸고, 프레임마다 멀리 있는 신호등의 남은 묶음을 그림.</summary>
    sealed class Host : MonoBehaviour
    {
        public static bool Alive { get; private set; }

        bool done;

        void Awake()
        {
            Alive = true;
            useGUILayout = false;
        }

        void OnDestroy() => Alive = false;

        void Update()
        {
            Signs.Editor.Update();
            if (done) return;
            done = true;
            try
            {
                Signals.Apply();
            }
            catch (Exception e)
            {
                CSModernLog.Exception(e, "신호등 바꾸기 · 원래 신호등으로 둠");
                Signals.Restore();
            }
        }

        void LateUpdate()
        {
            Signals.Flush();
            Signs.World.Draw(GetTool(), Signs.Editor.Open);
        }

        static Signs.SignTool GetTool() => ToolsModifierControl.toolController != null ? ToolsModifierControl.toolController.CurrentTool as Signs.SignTool : null;

        void OnGUI() => Signs.Editor.OnGUI();
    }
}
