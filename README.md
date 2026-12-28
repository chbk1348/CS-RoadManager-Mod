# Road Manager

Cities: Skylines 1의 도로 신호등과 보행등을 실물 치수로 새로 만든 일본형 · 한국형 LED 신호등으로 바꾸고, 국도와 고속도로 안내판을 직접 세우는 모드입니다. 개발 중입니다.

## 지금 되는 것

- **일본형**: 얇은 가로형 차량등(청 · 황 · 적), 보행등, 누름단추
- **한국형**: 챙 달린 가로형 4색등(적 · 황 · 좌회전 · 녹), 남은 시간 표시가 붙은 보행등, 누름단추
- 모드 설정에서 나라를 바꾸면 도시에 바로 보입니다.

신호가 바뀌는 때는 게임이 정한 그대로이고, 모양만 바꿉니다. 한국형의 좌회전 화살표는 녹색등과 함께 켜집니다. 신호등은 세이브에 남기는 것이 없어 모드를 빼면 원래 신호등으로 돌아갑니다.

### 안내판 세우기

모드 허브의 단추로 엽니다(허브가 없으면 열 수 없습니다).

- **국도 안내판**: 한국 방향 예고(교외 녹색 · 시내 파랑), 일본 방향 안내판
- **고속도로 안내판**: 한국 차로 지정과 출구점, 일본 갈림목. 문형이 길 폭과 차로 수에 맞게 섭니다.
- 지명, 로마자, 노선 번호를 직접 적습니다. 입력칸을 누르면 판에서 고치는 곳을 짚어 줍니다.
- 기둥은 길 가장자리에 붙고, 교차로까지 거리는 도로를 따라 잽니다.
- 놓은 안내판은 세이브에 따로 저장합니다. 모드를 빼면 안내판만 사라지고 세이브는 그대로 열립니다.

## 만들고 있는 것

이정표와 출구 예고, 분기점 한 벌 세우기, 주의 · 지시 표지를 준비하고 있습니다.

## 자료 출처

- 한국 고속도로 노선 표시: 위키미디어 커먼즈 `Korean Highway.svg`(대한민국 공공저작물)
- 글꼴: Noto Sans KR · Noto Sans JP · Barlow Semi Condensed(SIL Open Font License 1.1, `RoadManager/Fonts/OFL.txt`)

## 빌드

공용 화면 코드 [CSCommonUX](https://github.com/chbk1348/CSCommonUX)를 서브모듈로 씁니다.

```
git clone --recurse-submodules https://github.com/chbk1348/CS-RoadManager-Mod.git
cd CS-RoadManager-Mod/RoadManager
dotnet build -c Release -p:ManagedDir="<게임 폴더>\Cities_Data\Managed"
```

빌드가 끝나면 게임의 로컬 모드 폴더로 복사됩니다.
