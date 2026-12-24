# Rank Server

게임이 끝나면 클라이언트가 보내는 결과를 받아 저장하고 순위를 돌려주는 C++ TCP 서버입니다.

## 구성

```
Server/
├── RankServer.sln           솔루션 (Visual Studio 2022)
├── RankServer.vcxproj       서버 실행 파일 (시작 프로젝트)
├── RankCore.vcxproj         랭킹 처리 정적 라이브러리 (프로토콜, 저장소, select 서버)
├── NetCore.vcxproj          통신 정적 라이브러리 (프레임 조립, IOCP 서버)
├── MatchServer.vcxproj      매칭 서버 실행 파일
├── MatchCore.vcxproj        매칭 정적 라이브러리 (로비, 짝 찾기, 계정 저장)
├── RankTests.vcxproj        테스트 실행 파일
├── BenchServer.vcxproj      부하 측정용 서버 (select, IOCP 중 선택)
├── LoadClient.vcxproj       부하 측정 도구
├── Common.props             모든 프로젝트 공통 설정 (C++17, /utf-8, 경고 수준, ws2_32 링크, 출력 폴더)
├── src/                     서버 소스 (프로토콜, 프레임 조립, 저장소, 소켓 루프, main)
├── bench/                   부하 측정 소스와 스크립트
├── tests/                   테스트 소스
├── third_party/             외부 소스 (SQLite)
└── build.bat                명령줄 빌드 + 테스트
```

빌드 결과는 `bin/<구성>/`, 중간 파일은 `obj/`에 생기며 커밋하지 않습니다. 소스 파일을 추가하면 해당 `.vcxproj`와 `.vcxproj.filters`에도 넣어야 합니다.

## Visual Studio에서

1. `RankServer.sln`을 엽니다.
2. F5를 누르면 `RankServer`가 `--port 7777 --data runs.txt`로 실행됩니다. 기록 파일 `runs.txt`는 `Server/` 폴더에 생깁니다.
3. 테스트를 디버깅하려면 `RankTests`를 시작 프로젝트로 바꾸고 F5를 누릅니다.

## 명령줄에서

```
Server\build.bat          Release 빌드 후 테스트 실행
Server\build.bat Debug    Debug 빌드 후 테스트 실행
Server\bin\Release\RankServer.exe --port 7777 --data runs.txt
```

- `--port`: 기본값은 7777입니다. 게임의 `RunReporter` 인스펙터 값과 맞춰야 합니다.
- `--data`: 기록 파일입니다. 한 줄에 한 기록씩 저장하며, 서버를 다시 켜면 이 파일을 읽어 복구합니다.
- Ctrl+C로 종료합니다.

## 매칭 서버

게스트 로그인, RP가 비슷한 사람끼리 짝 찾기, 방 만들기까지 구현했습니다. 대전 진행과 게임 화면은 아직 구현 전입니다.

```
Server\bin\Release\MatchServer.exe --port 7778 --data match.db
```

```
클라이언트 ── Worker 스레드(IOCP) ──메시지──→ 로직 스레드 1개 ──계정 요청──→ 저장 스레드 1개 ── SQLite
                     ↑                            │    ↑                          │
                     └────────── 보내기 ──────────┘    └──────── 결과 ────────────┘
```

- **유령 방 방지.** 로그인, 대기, 대전 상태를 로직 스레드 하나가 다루고, 취소, 항복, 끊김이 모두 같은 함수로 방과 대기열을 정리합니다. 취소와 매칭이 겹치면 먼저 처리된 쪽 하나만 답으로 보냅니다.
- **묶음 저장.** 디스크를 기다리는 동안 쌓인 계정 요청을 한 트랜잭션으로 저장합니다. 1000명이 한꺼번에 새 계정을 만들어도 0.04초에 끝났습니다.
- **토큰.** 서버가 만든 32바이트 무작위 값을 기기에 한 번만 주고, DB에는 SHA-256 해시만 남깁니다. 통신 암호화(TLS)는 아직 없습니다.
- **확인.** 실제 소켓으로 1000명이 동시에 대기했을 때 정확히 500쌍이 되는지, 취소와 매칭과 끊김을 겹쳐도 방이 남지 않는지 테스트합니다.

## IOCP 서버와 부하 측정

매칭 서버가 쓰는 통신 계층입니다(`src/net/IocpServer`). 랭킹 서버는 select를 그대로 씁니다.

- Worker 스레드는 받기와 보내기만 처리하고, 메시지는 큐를 거쳐 로직 스레드 하나가 처리합니다. 그래서 게임 상태에는 락이 필요 없습니다.
- 걸어 둔 작업마다 세션의 `shared_ptr`을 들고 있어, 작업이 끝나기 전에 메모리가 해제되지 않습니다.
- 받기는 연결마다 항상 하나만 걸어 메시지 순서를 지키고, 연결을 정리하는 곳도 하나로 모았습니다.

같은 제출 처리를 두 방식에 올려, 연결마다 1초에 한 번씩 보내며 비교했습니다. CPU는 코어 1개가 100%입니다.

| 연결 수 | select 응답(중앙값) | IOCP 응답(중앙값) | select CPU | IOCP CPU |
|---|---|---|---|---|
| 50 | 0.09ms | 0.10ms | 0.4% | 0.4% |
| 1000 | 0.06ms | 0.06ms | 22% | 4.6% |
| 2000 | 0.40ms | 0.06ms | 100% | 8.8% |
| 5000 | 2.1ms | 0.05ms | 98% | 19% |

연결이 적으면 차이가 없고, 조용한 연결이 많아질수록 IOCP가 유리합니다. 모든 연결이 쉬지 않고 보내는 조건에서는 처리량이 비슷했습니다. 두 서버 모두 메시지를 스레드 하나가 처리하기 때문입니다. 서버와 부하 도구를 한 PC(Ryzen 9 7950X3D)에서 돌린 값이라 실제 네트워크 지연은 들어 있지 않습니다.

```
Server\build.bat
powershell -ExecutionPolicy Bypass -File Server\bench\bench.ps1                 연결마다 1초에 한 번
powershell -ExecutionPolicy Bypass -File Server\bench\bench.ps1 -Interval 0     응답을 받자마자 다시 보냄
```
