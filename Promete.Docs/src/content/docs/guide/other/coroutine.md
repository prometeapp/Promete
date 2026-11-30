---
title: コルーチン
description: PrometeのCoroutine/CoroutineManagerによる非同期処理・主なAPI・サンプル・注意点を解説します。
sidebar:
  order: 1
---

Unityライクなコルーチン機能を利用できます。コルーチンとは、複数フレームにまたがる非同期処理を簡潔に記述するための仕組みです。

## 基本の使い方
まず、プラグインとして `CoroutineManager` をアプリケーションに登録します。
```csharp
// プラグイン登録例（Program.cs）
var app = PrometeApp.Create()
    .Use<CoroutineManager>()
    .BuildWithOpenGLDesktop();

return app.Run<MainScene>();
```

`CoroutineManager` を受け取り、`Start`メソッドに `IEnumerator` を渡します。この `IEnumerator` を返すメソッド内の `yield return` にイールド命令（後述）を渡すことで、一定時間や条件で処理を遅延させることができます。


```csharp
// シーンでの利用例
public class MainScene(CoroutineManager coroutines, ConsoleLayer console) : Scene
{
    public override void OnStart()
    {
        coroutines.Start(MyCoroutine());
        console.Print("コルーチンを開始しました");
    }

    private IEnumerator MyCoroutine()
    {
        // 1秒待つ
        yield return new WaitForSeconds(1.0f);
        Console.WriteLine("1秒経過");
    }
}
```

## 主なAPI

- `coroutines.Start(IEnumerator)`<br/>コルーチンを開始
- `coroutines.Stop(Coroutine)`<br/>コルーチンを停止
- `coroutines.Clear()`<br/>全コルーチン停止

## コルーチンの終了条件
コルーチンは、以下の条件で終了・中断されます。
- 処理が終了したとき
- `Stop`メソッドが呼ばれたとき
- ハンドルされていない例外が発生したとき
  - 例外が発生すると即座に中断され、Errorコールバックが呼び出されます
  - Errorコールバックが登録されていない場合、アプリケーションはクラッシュします
- `yield break` が実行されたとき
- シーンが切り替わったとき
  - ただし、`Coroutine.KeepAlive()` メソッドを呼び出すことで、シーンが切り替わっても中断されなくなります

## イールド命令
コルーチンの中では、 `yield return` で以下のようなオブジェクト（イールド命令）を返すことで、処理を遅延できます。
- `WaitForSeconds(float seconds)`<br/>指定した秒数だけ待機します
- `WaitUntil(Func<bool> condition)`<br/>条件がtrueになるまで待機します
- `WaitWhile(Func<bool> condition)`<br/>条件がtrueの間だけ待機します
- `WaitForTask(Task task)`<br/>指定したTask/ValueTaskが完了するまで待機します
- `WaitUntilNextFrame()`<br/>次のフレームまで待機します（`yield return null` でも同等）

## 実行タイミング

`CoroutineManager` は `app.Update` を購読してコルーチンを進めます。フレーム内での位置は[1フレームの処理順](/guide/manual/app/#1フレームの処理順)を参照してください。

### 開始のタイミング

`Start` を呼んだ時点では、コルーチンの中の処理はまだ実行されません。最初の処理が実行されるのは、次に `CoroutineManager` がコルーチンを進めるときです。

- `CoroutineManager` より前に実行される処理（ノードの更新や `Scene.OnUpdate` など）から `Start` した場合は、**同じフレーム**のうちに実行されます
- コルーチンの中や `PostUpdate` など、`CoroutineManager` がコルーチンを進め始めた後に `Start` した場合は、**次のフレーム**で実行されます

`app.Update` を購読している処理から `Start` する場合は、`CoroutineManager` との[購読順](/guide/manual/plugin-system/#プラグインのインスタンス化タイミング)によって、どちらになるかが変わります。

コルーチンの中で `yield return` した `IEnumerator` も内部で `Start` されるため、子のコルーチンは次のフレームから進みます。

### 待機中の動き

- 待機中のイールド命令は、`KeepWaiting` が1フレームに1回だけ評価されます。`WaitUntil` や `WaitWhile` の条件も、1フレームに1回呼び出されます
- `yield return` したフレームでは `KeepWaiting` は評価されず、次のフレームから評価されます
- `KeepWaiting` が `false` になったら、そのフレームのうちに続きが実行されます

### WaitForSeconds の計測開始

`WaitForSeconds` は、生成した時点ではなく、`KeepWaiting` が最初に評価されたときから時間を数えます。つまり `yield return` した次のフレームが起点になるため、待ち時間は指定した秒数よりおよそ1フレーム長くなります。短い待機を何度も繰り返すと、このずれが積み重なる点に注意してください。

また、計測の開始時刻はインスタンスに保持されます。同じインスタンスを使い回すと2回目以降は正しく待てないため、待つたびに `new WaitForSeconds(...)` してください。

### メモリ確保

`yield return null` は、実行するたびに `WaitUntilNextFrame` のインスタンスを新しく確保します。

### 独自の実行クラスを作る場合

`Coroutine` のコンストラクタは公開されていないため、`CoroutineManager` を使わずに `Coroutine` を生成することはできません。独自の仕組みで `IEnumerator` を実行する場合は、実行中の状態を表す型を自分で用意してください。`YieldInstruction` とその派生クラスは公開されているので、`KeepWaiting` を評価すれば利用できます。

## コールバックの登録（Then, Error）

コルーチンが正常に完了したときや、例外で中断したときに呼び出されるコールバックを登録できます。

```csharp
coroutines
    .Start(MyCoroutine())
    .Then(() => Console.WriteLine("完了！"))
    .Error(ex => Console.WriteLine($"例外発生: {ex.Message}"));
```

- `Then(Action)`<br/>コルーチンが正常終了したときに実行されます
- `Error(Action<Exception>)`<br/>コルーチン内で例外が発生したときに実行されます
