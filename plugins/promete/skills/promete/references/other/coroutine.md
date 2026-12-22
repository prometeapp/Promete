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

- `coroutines.Start(IEnumerator)`<br/>コルーチンを開始。開始のタイミングは `DefaultStartTiming` に従います
- `coroutines.Start(IEnumerator, CoroutineStartTiming)`<br/>開始のタイミングを指定してコルーチンを開始します `(v2.5~)`
- `coroutines.DefaultStartTiming`<br/>`Start(IEnumerator)` で使われる開始のタイミングを取得・設定します `(v2.5~)`
- `coroutines.Stop(Coroutine)`<br/>コルーチンを停止
- `coroutines.Clear()`<br/>全コルーチン停止

## コルーチンの終了条件
コルーチンは、以下の条件で終了・中断されます。
- 処理が終了したとき
- `Stop`メソッドが呼ばれたとき
- ハンドルされていない例外が発生したとき
  - 例外が発生すると即座に中断され、Errorコールバックが呼び出されます
  - ただし、`Immediate` で開始したコルーチンの一歩目で発生した例外は、`Start` からは投げられず、次に `CoroutineManager` が更新されるときに中断されてErrorコールバックが呼び出されます（詳しくは「開始のタイミング」を参照）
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

既定の `NextFrame` では、`Start` を呼んだ時点でコルーチンの中の処理はまだ実行されません。最初の処理が実行されるのは、次に `CoroutineManager` がコルーチンを進めるときです。

- `CoroutineManager` より前に実行される処理（ノードの更新や `Scene.OnUpdate` など）から `Start` した場合は、**同じフレーム**のうちに実行されます
- コルーチンの中や `PostUpdate` など、`CoroutineManager` がコルーチンを進め始めた後に `Start` した場合は、**次のフレーム**で実行されます

`app.Update` を購読している処理から `Start` する場合は、`CoroutineManager` との[購読順](/guide/manual/plugin-system/#プラグインのインスタンス化タイミング)によって、どちらになるかが変わります。

コルーチンの中で `yield return` した `IEnumerator`（子のコルーチン）は、親と同じタイミングで開始されます。親が `NextFrame` なら子も次のフレームから進みます。親が `Immediate` なら、子の最初の `yield return` までその場で進みます。子が一歩目で終わっても、親の再開は次のフレームの更新になります。

#### Immediate `v2.5~`

`CoroutineStartTiming.Immediate` を指定すると、`Start` を呼んだその場で最初の処理を実行し、最初の `yield return` まで進めます。`Start` から戻った時点では、コルーチンは最初の `yield return` で待っている状態になります。

開始と最初の処理の間に1フレームの隙間を作りたくない場面に向いています。たとえば、UI を開くと同時に操作を抑制したい場合です。

1回だけ指定する場合は、`Start` の第2引数に渡します。

```csharp
coroutines.Start(MyCoroutine(), CoroutineStartTiming.Immediate);
```

アプリ全体の既定を変える場合は、初期化コードで `DefaultStartTiming` を設定します。設定した後の `Start(IEnumerator)` に効きます。個別に指定した `Start` は、既定より優先されます。

```csharp
using Promete;
using Promete.Coroutines;
using Promete.GLDesktop;

var app = PrometeApp.Create()
    .Use<CoroutineManager>()
    .BuildWithOpenGLDesktop();

app.GetPlugin<CoroutineManager>().DefaultStartTiming = CoroutineStartTiming.Immediate;

return app.Run<MainScene>();
```

`Immediate` の動きで注意する点は次のとおりです。

- 一歩目で終わった場合は、`Start` から戻った時点で完了しています。`IsRunning` は `false` になり、`Then` を登録した瞬間にそのコールバックが1度だけ呼ばれます
- 一歩目で例外が出た場合は、`Start` からは投げられません。例外は次に `CoroutineManager` が更新されるときに `Error` コールバックへ渡されます。`Start` が更新より前に呼ばれた場合は、同じフレームの更新で渡されることもあります。`Error` が登録されていなければ、そのときの更新から例外が投げられ、アプリケーションはクラッシュします
- 2歩目以降は、どこから開始しても次のフレームから進みます
- v2 の既定は `NextFrame` です。v3 では既定を `Immediate` にする予定で、`NextFrame` は当面残します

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

- `Then(Action)`<br/>コルーチンが正常終了したときに実行されます。`Immediate` で開始し、一歩目で終わったコルーチンでは、`Then` を登録した瞬間に実行されます `(v2.5~)`
- `Error(Action<Exception>)`<br/>コルーチン内で例外が発生したときに実行されます
