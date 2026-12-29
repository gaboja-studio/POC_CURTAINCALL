---
summary: 새 필드가 직렬화되지 않은 공유 설정 에셋을 SerializedObject로 저장하면 관련 없는 누락 필드까지 수백 줄이 함께 기록됨
status: active
updated: 2026-12-23
source: Task-20261220-244
---

# 설정 에셋 일부 값만 저장하기

## 언제 읽나

코드 기본값을 바꿨는데 에디터의 설정 ScriptableObject 값이 그대로일 때. 에셋에 그 필드가 아직 없으면 메모리의 이전 기본값이 남는다.

## 함정

`SerializedObject`로 값 하나를 고친 뒤 `SaveAssetIfDirty`를 하면, 그동안 에셋에 기록되지 않은 다른 기능의 필드가 전부 같이 써진다. Task-244에서는 TightropeSettings.asset에 884줄이 추가돼 다른 담당자 설정까지 바뀐 것처럼 보였다.

## 대처

1. 내가 만든 에셋 변경을 `git checkout -- <asset>`으로 되돌린다.
2. 바꿀 기능의 필드 줄만 YAML에 직접 넣는다. 들여쓰기와 줄바꿈 형식은 기존 파일에 맞춘다.
3. `AssetDatabase.ImportAsset(path, ForceUpdate)` 뒤 런타임 값을 읽어 확인한다.
