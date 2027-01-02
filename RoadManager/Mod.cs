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
            new(Version, "2026-12-29",
                "[수정] 정지선이 차선이 시작되는 자리에 그려져 차선이 정지선을 넘어 나오지 않아요",
                "[개선] 도로마다 제각각이던 신호등 기둥이 정지선 옆에 서요",
                "[신규] 일본 요금소 예고에 요금소 이름이 저절로 들어가요(예: 大阪料金所). 한국형은 규정 글 '요금내는곳'을 적는 판이라 그대로 둬요",
                "[개선] 한국 문형 안내판에 지명 없이 노선 번호만 적어도 판이 보여요",
                "[수정] 교차로의 길을 철거하고 세이브를 다시 열어도, 진입로별로 꺼 둔 횡단보도와 정지선이 다른 길로 옮겨 가지 않아요",
                "[수정] 정지선이 정한 굵기(45cm)와 자리대로 그려져요. 교차로를 옮겨 길 방향이 바뀌면 노면 표시도 따라 바뀌어요",
                "[수정] 숨긴 요금소가 세이브를 다시 열 때 다시 나타나지 않고, 철거한 나들목의 이름이 새 안내판에 들어가지 않아요",
                "[수정] '도로 이름 되돌려 두기'를 켜면 바로 이름을 되돌려요. 게임이 지은 이름과 같은 이름의 노선에서도 직접 지은 이름이 돌아와요",
                "[수정] 자동 채우기를 되돌려도 그 뒤에 직접 고친 글과 자리는 남아요. 이정표의 목적지를 다시 찍어도 직접 고친 로마자와 번호를 바꾸지 않아요",
                "[수정] '되돌리기'나 펼친 목록을 누를 때 그 밑의 지도까지 눌리지 않아요. 적던 한글이 끝나기 전에 지도를 눌러도 마지막 글자가 남아요",
                "[수정] 글을 고치자마자 다른 안내판을 골라도 앞 안내판의 그림이 새 글로 바뀌어요",
                "[수정] 갈림목 뒤에서 본선이 크게 굽어도 나가는 쪽의 왼쪽과 오른쪽이 뒤바뀌지 않고, 들어갈 수 없는 길의 노선을 적지 않아요",
                "[수정] 철거한 도로의 정체가 새 도로에 남지 않고, 노선별 소통은 노선이 실제로 지나는 길이로 셈해요. 길이 없어진 전광판에 '앞길 원활'이 나오지 않아요",
                "[개선] 노면 표시가 많은 도시에서 교차로를 살피는 일을 줄였어요",
                "[신규] 주의 · 지시 표지 아래에 거리 보조판을 달아요. '100m 앞부터'와 '여기부터 500m'(일본은 この先100m, ここから50m) 가운데 고르고, 거리를 정하거나 지도에서 자리를 찍으면 도로를 따라 재요",
                "[신규] 놓은 안내판을 지명이나 노선 번호로 찾고 종류로 골라 봐요. 서 있던 길을 못 찾거나, 목적지까지 길이 끊겼거나, 빈 칸이 남은 안내판은 '확인 필요'로 모아 까닭을 알려 줘요",
                "[신규] 놓은 안내판을 고르고 '같은 모양으로 놓기'를 누르면 바탕, 기둥, 켜고 끈 것을 그대로 가져와 다른 길에 놓아요. 지명과 번호는 새 길을 보고 채워요",
                "[개선] 놓은 안내판 목록에 표지판 그림이 보이고, 찾은 안내판만 자동으로 채울 수 있어요",
                "[수정] 자동 채우기가 일본 이정표에 직접 적은 번호를 바꾸지 않고, 되돌려도 그 뒤에 새로 찍은 목적지는 남아요",
                "[신규] 안내판의 노선 표시, 이름판, 거리, 방위, 로마자, 둘째 지명, 목적지를 하나씩 켜고 끌 수 있어요. 끄면 남은 글이 빈자리를 메우고, 다시 켜면 적어 둔 글이 돌아와요",
                "[수정] 노선이 지나는 길을 반대 방향으로 뒤집어 노선에서 빠져도 원래 도로 이름으로 돌아와요",
                "[신규] 노선이 지나지 않는데 노선과 이름이 같은 길이 있으면 노선 화면에서 수를 알려 주고 이름을 지울 수 있어요",
                "[수정] 일본 전광판을 고속도로에서 일반도로로 옮겨도 길게 적은 문구가 지워지지 않아요",
                "[수정] 교차로를 고치는 동안 횡단보도와 정지선 설정이 사라지지 않아요. 교차로가 없어진 것은 노면 표시 화면에서 모아 지워요",
                "[수정] 교차로 하나를 그리지 못해도 다른 교차로의 노면 표시는 그대로 보여요",
                "[개선] 모두 자동 채우기를 되돌릴 수 있고, 노면 표시를 되돌려도 그 사이에 한 일은 남아요",
                "[개선] 표지판을 만들고 고치는 창이 화면 아래에 넓게 펼쳐져요. 왼쪽부터 모양, 표지판, 놓기 차례예요",
                "[신규] 표지판 글을 판에 바로 적어요. 창의 표지판 그림이나 길 위의 안내판에서 글자를 누르고 적으면 돼요. Tab 을 누르면 다음 글자로 넘어가요",
                "[신규] 일본형 요금소 예고 · 입구 · 기둥 한쪽 출구 안내판에 보라색 ETC 전용 판을 켜고 끌 수 있어요",
                "[신규] 이정표를 고르면 목적지까지 가는 길이 지도에 선으로 보이고, 목적지마다 지명과 거리가 떠요",
                "[수정] 왼쪽으로 나가는 출구에서는 한국 안내판의 화살표도 왼쪽 위를 봐요",
                "[개선] 게임이 고속도로에 세우는 파란 기본 표지를 숨겨요. 직접 세운 안내판만 보여요",
                "[신규] 일본 거리표의 분기점 줄에 갈아탈 고속도로의 번호와 이름이 나와요",
                "[신규] 주의 · 지시 표지: 한국과 일본의 표지를 그림을 보고 골라 길가에 세워요",
                "[신규] 도로명 안내판: 한국은 만나는 길 이름과 방향마다 도로 이름, 일본은 길 이름을 적는 작은 판이 있어요. 앞 교차로를 보고 이름이 저절로 채워져요",
                "[수정] 가드레일 · 방음벽이 합류 차로가 붙은 곳에서 끊기지 않고 바깥 끝을 따라 서요",
                "[개선] 도시를 열 때와 안내판이 많은 곳으로 화면을 옮길 때 멈칫하던 것을 줄였어요. 안내판과 전광판 그림을 게임 화면과 따로 도는 계산으로 만들어요",
                "[개선] 고속도로 지도 오버레이: 일본 고속도로 번호 마크를 모따기 3겹 녹색 · 흰색 테두리 디자인으로 바꾸고, 노선 마크와 분기점 · 나들목 표지 크기를 조절할 수 있어요",
                "[수정] 분기점 · 나들목이나 분리된 고속도로 노선 오버레이를 수정하려고 눌렀을 때 반응이 없던 문제를 고쳤어요",
                "[신규] 노선에서 고속도로 이름 지정을 누르고 도로를 선택하면 분기점 사이의 구간을 찾아 이름을 붙일 수 있어요",
                "[신규] 노면 표시(자동 마킹): 보도가 있는 3갈래 이상 교차로에 횡단보도와 진입 차로 정지선을 자체 렌더링으로 그려요. 교차로를 눌러 개별 추가 · 진입로별 수정하거나 '모든 교차로 자동 마킹'으로 한 번에 적용해요",
                "[신규] 도로 옆 검은 테두리 지우기: 땅이 뚝 떨어지는 곳에서 도로 가장자리가 시커멓게 물들던 것을 지워요. 도로 테두리 지우기 모드를 이 모드에 합친 것이라 그 모드는 꺼도 돼요. 설정에서 끌 수 있어요",
                "[신규] 대중교통 모드와 이어져요. 그 모드에서 정한 방위 도시와 요금소 이름이 안내판에 들어가고, 교통 상황판의 막히는 길에 지나는 버스 노선 수가 보여요",
                "[수정] 대중교통 모드로 구역을 지정한 고속도로에서 안내판 기둥이 갓길 안쪽에 서던 것을 고쳤어요",
                "[개선] 가드레일과 방음벽이 버스 정류장 앞을 막지 않고 앞뒤 10m를 비워요",
                "[신규] 노선: 시작과 끝을 누르면 도로를 따라 이어지고, 번호와 이름을 적으면 지나는 도로의 이름이 함께 바뀌어요. 노선을 지우면 원래 이름으로 돌아와요",
                "[신규] 도로 시설물: 가드레일 · 중앙분리대 · 방음벽을 시작과 끝만 눌러 길을 따라 한 번에 세워요. 교차로와 갈림길에서는 저절로 끊겨요",
                "[신규] 울타리 에셋: 창작마당의 가드레일 · 방음벽 · 중앙분리대 · 울타리 네트워크를 모두 불러와 길을 따라 놓아요. 놓은 것은 게임에 그대로 저장돼요",
                "[신규] 도로 전광판(한국 · 일본): 앞길의 첫 정체까지 거리와 길이, 비 · 눈 · 안개, 재난 대피, 직접 적은 문구를 번갈아 보여 줘요. 고속도로 쪽은 문형, 국도 쪽은 기둥에 달려요",
                "[신규] 교통 상황판: 달리는 차의 속도를 재서 도시 평균 속도와 흐름, 막히는 길 순위, 노선별 소통을 보여 주고 도로에 원활 · 서행 · 정체 색을 칠해요",
                "[신규] 출구 · 입구 안내판 세트: 고속도로가 갈라지는 곳이나 들어가는 연결로를 한 번 누르면 출구 예고부터 나가는 곳까지 알맞은 거리에 한 번에 서요",
                "[신규] 새 안내판: 한국 나가는 곳 · 진입부, 일본 고속도로 입구",
                "[신규] 고속도로 출구점 안내판을 문형 대신 기둥 한쪽이나 양쪽에도 달 수 있어요. 양쪽은 길이 갈라지는 끝에 서서 곧은 쪽과 나가는 쪽을 함께 알려요. 놓은 것도 눌러서 바꿔요",
                "[신규] 한국 분기점(JCT) 안내판: 두 갈래로 갈라지는 Y형 예고를 기둥 하나에 달아요. 출구점 판에는 노선 위에 방향(동E 등)을 적을 수 있어요",
                "[신규] 고가도로: 안내판이 다리 옆면에 붙인 콘크리트 받침 위에 서고, 판 높이를 길에서 재요. 갈라지는 끝의 안내판도 두 다리 사이에 서요",
                "[수정] 땅에서 1.5~4m 높은 길에서 기둥이 아래 땅에 서서 판이 차로에 낮게 걸리던 것을 고쳤어요. 먼저 놓은 것은 도구를 열면 저절로 옮겨져요",
                "[수정] 놓을 자리를 보여 주는 선이 판 위에까지 칠해지지 않아요",
                "[수정] 도로 수를 늘리는 모드를 쓰는 큰 도시에서 다시 열면 놓은 울타리 에셋이 목록에서 빠지고, 원래 도로 이름을 잃을 수 있던 문제",
                "[수정] 멀리서 보는 안내판과 전광판 그림이 빠지고 로그에 오류가 수천 줄 쌓이던 문제를 고쳤어요",
                "[개선] 안내판이 많은 곳으로 화면을 옮길 때 순간 멈칫하던 것을 줄였어요. 판을 한 프레임에 하나씩 만들어요",
                "[신규] 분기점 · 나들목: 고속도로가 갈라지는 곳을 저절로 찾아 분기점(JCT) · 나들목(IC) · SA · PA · 요금소로 나눠요. 번호와 이름을 한 번 적으면 안내판과 이정표에 들어가고, 고치면 함께 바뀌어요. 틀린 판정은 손으로 고칠 수 있어요",
                "[신규] 놓은 안내판을 지도에서 바로 끌어 옮기고, 둘레에 뜨는 회전판을 끌어 돌려요. 높이는 10cm씩 바꾸고, 단추 하나로 처음 자리로 돌아가요",
                "[신규] 이름을 한국어로 적으면 로마자가 저절로 채워져요. 일본형 안내판에는 이름도 일본어로 바뀌어 그려져요. 큰 도시는 한자, 나머지는 가타카나예요. 직접 적은 로마자는 그대로 둬요",
                "[신규] 평소 지도에도 분기점(JCT) · 나들목(IC) · 휴게소(SA · PA)가 녹색 이름표로 떠요. 두 줄로 적고, 한자로 못 바꾼 이름은 가타카나 없이 한 줄로 적어요. 휴게소는 상행과 하행을 따로 알려 줘요. 분기점 · 나들목 화면에서 끌 수 있어요",
                "[신규] 차를 누르면 정보 창 아래에 어느 나들목으로 나가는지, 어느 분기점에서 갈아타는지, 다음은 어디인지 거리와 함께 알려요. 휴게소에서 쉬는 차도 알려 줘요. 설정에서 끌 수 있어요",
                "[신규] 막힌 분기점 · 나들목에 서 있거나 휴게소에서 쉬는 시민이 그 이름으로 치퍼에 글을 올려요. 설정에서 끌 수 있어요",
                "[개선] 새로 세우는 안내판은 모든 글이 빈 칸으로 시작해요. 노선 번호와 분기점 이름은 길을 보고 채워져요",
                "[신규] 노선 번호를 단추로 무작위로 정해요. 고속도로 · 국도 · 지방도마다 실제 번호 범위에서 아직 안 쓴 번호를 골라요. 한국은 남북으로 뻗으면 홀수, 동서로 뻗으면 짝수예요",
                "[신규] 자동 채우기: 안내판의 노선 번호, 분기점 · 나들목의 번호와 이름, 곧은 쪽과 나가는 쪽 지명, 이정표의 다음 세 곳과 거리가 길을 보고 채워지고, 도로나 이름을 고치면 따라 바뀌어요. 직접 적은 칸은 그대로 둬요",
                "[신규] 자동 채우기 단추: 안내판 하나를 다시 채우거나, 놓은 안내판 모두의 빈 칸을 한 번에 채워요",
                "[개선] 분기점 · 나들목의 번호가 고속도로 노선의 기점부터 차례로 붙고, 구역 밖에 있어도 가까운 구역 이름이 들어가요",
                "[개선] 큰 도시에서 교통 상황판과 전광판이 지금 상황을 몇 배 빨리 따라가요",
                "[수정] 교통 상황판의 색이 모든 도로에 칠해져요. 차가 적은 길과 터널이 빠지거나, 멀리서 보면 원활이 사라지거나, 교차로와 굽은 길에서 선이 끊기던 문제를 고쳤어요. 터널은 점선이에요",
                "[수정] 속도 값이 잘못된 차가 하나라도 있으면 교통 상황판이 멈추고 오류가 쌓이던 문제를 고쳤어요",
                "[개선] 지도에서 고르거나 찍는 자리 표시를 새로 그렸어요. 기둥 자리는 고리, 찍은 점은 테두리 있는 점으로 보이고, 멀리서 봐도 크기가 같아요. 시작점은 흰 점이에요",
                "[수정] 신호등이 교차로에서 너무 멀리 떨어져 있던 도로 에셋에서도 횡단보도 바로 옆에 서요. 모드를 끄면 원래 자리로 돌아가요",
                "[수정] 합류 · 분기 구간과 폭이 바뀌는 자리에서 문형 기둥이 아스팔트 한가운데에 서던 문제를 고쳤어요. 같은 방향으로 맞닿은 길까지 재서 바깥쪽 끝에 서고, 이미 세운 것도 도구를 열면 맞춰져요",
                "[수정] 고속도로에서 안내판 기둥이 갓길 안쪽에 서던 문제를 고쳤어요. 이제 아스팔트 끝에 서고, 이미 세운 것도 도구를 열면 새 자리로 맞춰져요",
                "[신규] 휴게소 · 요금소 예고: 길가를 누르면 앞쪽 휴게소나 요금소까지 도로를 따라 잰 거리와 이름이 들어가요. 한국형과 일본형이 있고 식사, 주유, 정비 같은 시설 그림을 골라요",
                "[신규] 안내판을 놓으면 노선 칸이 길에 맞게 채워져요. 곧은 쪽은 서 있는 길, 갈라지는 쪽은 앞 갈림목의 연결로가 닿는 노선이에요. 손으로 적은 칸은 그대로 두고, 놓은 안내판은 단추로 다시 채워요",
                "[개선] 지도 위 일본 고속도로 마크는 이름을 빼고 번호만 보여요",
                "[개선] 상행 · 하행이 따로인 노선은 마크가 두 길의 가운데에 떠요",
                "[개선] 지도 위 노선 마크를 화면 크기에 꼭 맞게 그려 번호가 또렷해요. 길을 덜 가리게 크기도 줄였어요",
                "[개선] 안내판과 시설물이 쓰는 메모리를 크게 줄이고, 멀리 떠나면 모양을 버려요",
                "[수정] 노선과 같은 이름을 직접 지어 둔 도로와 업그레이드한 도로도 노선을 지우면 원래 이름으로 돌아와요",
                "[수정] 옮기는 중에 지우기, 나가는 곳 안내판 고치기, 끊겼던 길을 다시 이은 뒤의 거리가 바르게 동작해요",
                "[수정] 한 차로 연결로의 문형에서 갈라지는 쪽 판이 빠지지 않아요",
                "[신규] 안내판의 노선 칸에서 노선을 고르면 번호와 이름이 채워지고, 노선을 고치면 이어진 안내판도 함께 바뀌어요",
                "[신규] 길 위에 국도 · 고속도로 마크와 번호가 떠요. 노선 화면에서 끌 수 있어요",
                "[신규] 노선을 따라 1km마다 거리 표지가 서요. 노선마다 끌 수 있어요",
                "[신규] 안내판을 길 가장자리에 맞추지 않고 누른 자리에 그대로 놓아요. '놓는 곳'에서 '길에 맞춤'으로 바꿀 수 있어요. 방향과 앞길 거리는 가까운 길에서 받아요",
                "[개선] 자동 채우기: 앞에 이름 있는 분기점이 없으면 길이 지나는 구역이나 그 방향의 가까운 구역 이름을 적고, 둘째 지명도 채워요. 그래도 비는 칸은 까닭을 알려 줘요",
                "[수정] 일반도로에 놓은 이정표가 자동으로 채워지지 않던 것, 갈라지는 곳이 멀면 지명이 통째로 비던 것을 고쳤어요",
                "[개선] 안내판 메뉴를 국도(지방도)와 고속도로로 나누고, 그 아래에서 표지판 종류를 바로 골라요. 출구 예고와 분기점 예고, 휴게소 예고와 요금소 예고가 따로 있어요",
                "[신규] 방향 안내판(한국 방향 예고 · 일본 방향 안내판): 지명 · 로마자 · 노선 번호를 직접 적어 길 가장자리에 세워요",
                "[신규] 출구 · 분기점 안내판(한국 차로 지정 · 출구점, 일본 갈림목): 문형이 길 폭과 차로 수에 맞게 서요",
                "[신규] 출구 · 분기점 예고(한국 422 · 일본 분기점 예고): 나가는 곳까지 거리를 도로를 따라 재서 적어요. 출구 · 분기점 안내판에도 거리를 적을 수 있어요",
                "[신규] 이정표(한국 421 · 일본 거리표): 목적지를 지도에서 찍으면 줄마다 거리를 재요. 도로를 고치면 다시 재요",
                "[신규] 놓은 안내판의 판이나 기둥을 누르면 새로 놓던 중이어도 바로 고칠 수 있어요",
                "[수정] 고속도로 문형의 기둥이 반대 차로로 넘어가지 않고 상행 · 하행 사이에 서요",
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
            PerfWatch.On = () => CSModernLog.Detailed || System.AppDomain.CurrentDomain.GetData("CSCommonUX.Perf.v1") != null; // 모드 허브의 '성능 기록'도 따름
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

        /// <summary>평소 화면에서도 길 위에 노선 표시(국도 · 고속도로 마크와 번호)를 띄움.</summary>
        public bool RouteMarks = true;

        /// <summary>지도 위 노선 마크 크기(논리 px, 20 ~ 56).</summary>
        public int RouteMarkSize = 32;

        /// <summary>평소 화면에서도 분기점(JCT) · 나들목(IC)의 번호와 이름을 띄움.</summary>
        public bool PlaceMarks = true;

        /// <summary>지도 위 분기점 · 나들목 표지 크기(%, 70 ~ 140).</summary>
        public int PlaceMarkSize = 100;

        /// <summary>차 정보 창 아래에 나가는 나들목 · 쉬는 휴게소를 알림.</summary>
        public bool CarNotes = true;

        /// <summary>시민이 치퍼에 막힌 분기점 · 나들목과 휴게소 이야기를 올림.</summary>
        public bool Chirps = true;

        /// <summary>도로 옆 검은 테두리를 지움.</summary>
        public bool CleanEdges = true;

        public static void Load() => Current = Load<Setting>(FilePath);

        public static void Save() => Save(FilePath, Current);
    }

    public sealed class OptionsPanel : CSModernOptionsPanel
    {
        protected override string LogoIcon => "M9 2h6a3 3 0 0 1 3 3v14a3 3 0 0 1-3 3H9a3 3 0 0 1-3-3V5a3 3 0 0 1 3-3zM12 5v2M12 11v2M12 17v2";

        protected override void Build()
        {
            var page = AddPage("일반");
            var look = page.Section("신호등 모양", "도로의 신호등과 보행등이 모두 바뀌어요");
            look.Steps("나라", "일본형은 얇은 3색등, 한국형은 챙 달린 4색등이에요. 한국형의 좌회전 화살표는 녹색등과 함께 켜져요.", new[] { "일본", "한국" }, () => Setting.Current.Korean ? 1 : 0, i =>
            {
                Setting.Current.Korean = i == 1;
                Setting.Save();
                Signals.Restyle();
            });
            page.Section("도로").Toggle("도로 옆 검은 테두리 지우기", "땅이 뚝 떨어지는 곳에서 도로 가장자리가 시커멓게 물드는 것을 지워요. 땅의 높이는 바뀌지 않아요. 바꾸면 화면 가까운 곳부터 몇 초에 걸쳐 보여요.", () => Setting.Current.CleanEdges, on =>
            {
                Setting.Current.CleanEdges = on;
                Setting.Save();
                Roads.Edges.All();
            });
            var talk = page.Section("분기점 · 나들목 · 휴게소");
            talk.Toggle("차 정보에 가는 곳 보이기", "차를 누르면 정보 창 아래에 어느 나들목으로 나가는지, 어느 분기점에서 갈아타는지, 어느 휴게소에서 쉬는지 알려요.", () => Setting.Current.CarNotes, on =>
            {
                Setting.Current.CarNotes = on;
                Setting.Save();
            });
            talk.Toggle("시민이 길 소식 올리기", "막힌 분기점 · 나들목에 서 있거나 휴게소에서 쉬는 시민이 가끔 치퍼에 글을 올려요. 글은 세이브에 남지 않아요.", () => Setting.Current.Chirps, on =>
            {
                Setting.Current.Chirps = on;
                Setting.Save();
            });
            page.Section("노선").Toggle("도로 이름 되돌려 두기", "켜면 노선이 바꾼 도로 이름을 모두 원래대로 돌려요. 모드를 빼기 전에 켜고 저장하세요. 끄면 다시 붙이고, 도시마다 따로 기억해요.", () => Roads.Names.Off, on =>
            {
                Roads.Names.Off = on;
                if (on) Roads.Names.Undo(); // 길을 다시 찾기 전에 저장해도 되돌린 이름이 남게 먼저 한 번
                // 업그레이드해 번호가 바뀐 구간까지 되돌리게 길을 다시 찾은 뒤 맞춤
                Roads.Lines.SolveAll();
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
            // 부품과 재질을 불러오는 화면에서 미리 읽음(첫 프레임에 읽으면 멈칫함)
            if (Signs.SignSave.All.Length > 0)
                try { Signs.SignModel.Load(); }
                catch (Exception e) { CSModernLog.Exception(e, "안내판 부품 미리 읽기 · 그릴 때 다시 읽음"); }
            host = new GameObject("RoadManager");
            host.AddComponent<Host>();
            Roads.Places.Again();
            Signs.Route.Clear(); // 앞 도시의 마지막 프레임이 남긴 것 없이 거리를 다시 재게
            Roads.Edges.Start();
        }

        public override void OnLevelUnloading()
        {
            if (host != null) UnityEngine.Object.Destroy(host);
            host = null;
            Signs.Editor.Reset();
            Roads.Edges.Clear();
            Roads.Lines.Clear();
            Roads.Places.Clear();
            Roads.Trip.Clear();
            Roads.Talk.Clear();
            Roads.Guests.Clear();
            Transit.Clear();
            Signs.Reading.Forget();
            Traffic.Speeds.Clear();
            Traffic.Flows.Clear();
            Signs.World.Reset();
            Fixtures.Fences.Reset();
            Fixtures.FixtureSave.Clear();
            Fixtures.Walls.Clear();
            Markings.Paint.Reset();
            Markings.MarkingSave.Clear();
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

        readonly PerfWatch updating = new("Road Manager 매 프레임"), drawing = new("Road Manager 안내판 · 시설물 그리기");

        void Update()
        {
            updating.Begin();
            Signs.Editor.Update();
            Roads.Edges.Step();
            updating.End();
            if (done) return;
            done = true;
            Fixtures.Walls.Mark();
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
            drawing.Begin();
            Signals.Flush();
            Signs.World.Draw(GetTool(), Signs.Editor.Open);
            drawing.End();
        }

        static Signs.SignTool GetTool() => ToolsModifierControl.toolController != null ? ToolsModifierControl.toolController.CurrentTool as Signs.SignTool : null;

        void OnGUI() => Signs.Editor.OnGUI();
    }
}
