# Road Manager

Cities: Skylines 1의 도로 신호등과 보행등을 실물 치수로 새로 만든 일본형 · 한국형 LED 신호등으로 바꾸는 모드입니다. 개발 중입니다.

## 지금 되는 것

- **일본형**: 얇은 가로형 차량등(청 · 황 · 적), 보행등, 누름단추
- **한국형**: 챙 달린 가로형 4색등(적 · 황 · 좌회전 · 녹), 남은 시간 표시가 붙은 보행등, 누름단추
- 모드 설정에서 나라를 바꾸면 도시에 바로 보입니다.

신호가 바뀌는 때는 게임이 정한 그대로이고, 모양만 바꿉니다. 한국형의 좌회전 화살표는 녹색등과 함께 켜집니다. 세이브에 남기는 것이 없어 모드를 빼면 원래 신호등으로 돌아갑니다.

## 만들고 있는 것

한국 · 일본 도로 표지판을 자동으로 바꾸고, 지명을 직접 적은 안내판을 원하는 곳에 세우는 기능을 준비하고 있습니다.

## 빌드

공용 화면 코드 [CSCommonUX](https://github.com/chbk1348/CSCommonUX)를 서브모듈로 씁니다.

```
git clone --recurse-submodules https://github.com/chbk1348/CS-RoadManager-Mod.git
cd CS-RoadManager-Mod/RoadManager
dotnet build -c Release -p:ManagedDir="<게임 폴더>\Cities_Data\Managed"
```

빌드가 끝나면 게임의 로컬 모드 폴더로 복사됩니다.
