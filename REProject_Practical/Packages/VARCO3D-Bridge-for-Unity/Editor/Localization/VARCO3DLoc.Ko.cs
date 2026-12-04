using System.Collections.Generic;

namespace NCAI.VARCO3D.Bridge
{
    internal static partial class VARCO3DLoc
    {
        /// <summary>
        /// Korean. Keys must match VARCO3DLoc.En.cs. Unity terms follow the
        /// Korean Unity editor / manual (프리팹, 머티리얼, 텍스처, 씬); product,
        /// shader and rig-type names (VARCO3D, USDZ, URP/Lit, Generic) stay as-is.
        /// </summary>
        private static readonly Dictionary<string, string> Ko = new Dictionary<string, string>
        {
            // Connection
            ["section.connection"] = "연결",
            ["status.connected"] = "연결됨 (포트 {0})",
            ["status.disconnected"] = "연결 안 됨",
            ["button.connect"] = "VARCO3D 연결",
            ["button.disconnect"] = "연결 해제",
            ["hint.portInUse"] =
                "포트 {0}을(를) 이미 사용 중입니다. 다른 Unity 에디터에서 VARCO3D가 연결되어 있을 수 있습니다. " +
                "그쪽에서 연결을 해제한 뒤 여기서 다시 연결하세요.",
            ["hint.portStale"] =
                "포트 {0}을(를) 응답하지 않는 연결이 점유하고 있습니다. 이 Unity 에디터나 다른 Unity 에디터의 " +
                "이전 세션에서 남은 것일 수 있습니다. 해당 Unity 에디터를 다시 시작하면 해제됩니다.",

            // Import list
            ["section.history"] = "가져온 에셋",
            ["history.usage"] =
                "클릭: 선택\n" +
                "Shift / Ctrl + 클릭: 여러 개 선택\n" +
                "더블 클릭 / Enter: 프리팹 열기\n" +
                "드래그: 씬 또는 하이어라키에 배치\n" +
                "행 버튼 (마우스를 올리면 표시): 프리팹 재생성, 탐색기에서 보기, 삭제\n" +
                "Delete 키: 삭제",
            ["history.empty"] = "아직 가져온 에셋이 없습니다. VARCO3D에서 Unity로 보낸 에셋이 여기에 표시됩니다.",
            ["history.noPrefab"] = "프리팹 없음 — 프리팹 재생성으로 만들 수 있음",
            ["history.rig.humanoid"] = "Humanoid",
            ["history.rig.generic"] = "Generic",
            ["history.rig.static"] = "정적 메시",
            ["history.moreWarnings"] = "… 외 {0}개",
            ["history.copyWarningsHint"] = "클릭하면 경고 전체를 복사합니다.",
            ["history.menu.rebuild"] = "프리팹 재생성",
            ["history.menu.revealWindows"] = "탐색기에서 보기",
            ["history.menu.revealMac"] = "Finder에서 보기",
            ["history.menu.revealOther"] = "포함 폴더 열기",
            ["history.menu.delete"] = "삭제",
            ["dialog.delete.title"] = "가져온 에셋을 삭제할까요?",
            ["dialog.delete.message"] =
                "에셋 폴더 {0}개를 휴지통으로 옮깁니다:\n\n{1}\n\n" +
                "이미 씬에 배치된 오브젝트는 프리팹 연결이 끊어집니다.",
            ["dialog.delete.more"] = "… 외 {0}개",
            ["dialog.delete.ok"] = "삭제",
            ["dialog.cancel"] = "취소",

            // Options
            ["section.options"] = "옵션",
            ["option.placeInScene"] = "가져올 때 씬에 배치",
            ["option.placeInScene.tooltip"] =
                "새로 가져온 에셋을 현재 활성화된 씬에 배치합니다. 프리팹 재생성은 씬에 배치하지 않습니다.",
            ["hint.builtInMaterial.unsupported"] =
                "현재 렌더 파이프라인이 Built-in, URP, HDRP가 아니어서 가져온 에셋에 머티리얼이 생성되지 않습니다.",
            ["option.createHumanoid"] = "휴머노이드 아바타 생성",
            ["option.createHumanoid.tooltip"] =
                "휴머노이드 리그이면 휴머노이드 아바타를 생성하고 애니메이션 클립을 휴머노이드로 베이크합니다. " +
                "휴머노이드가 아닌 리그는 자동으로 Generic으로 처리됩니다.",
            ["option.cleanupUnused"] = "프리팹 재생성 시 사용하지 않는 파일 정리",
            ["option.cleanupUnused.tooltip"] =
                "프리팹을 재생성할 때 이전 프리팹에는 있었지만 새 프리팹이 더 이상 사용하지 않는 파일" +
                "(예: 휴머노이드 아바타 생성을 끈 뒤의 아바타)을 휴지통으로 옮깁니다. " +
                "끄면 파일을 그대로 두고 콘솔에 목록을 출력합니다.",
            ["progress.rebuild"] = "프리팹 재생성 중 ({0}/{1})",

            // ⋮ menu
            ["link.openWeb"] = "VARCO3D 열기",
            ["link.openGuide"] = "사용자 가이드 열기",

            // Language
            ["language.label"] = "언어",
            ["language.auto"] = "자동 (시스템)",
        };
    }
}
