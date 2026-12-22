---
title: オーディオプレイヤー
description: PrometeのAudioPlayerによる音声再生・主なAPI・サンプル・注意点を解説します。
sidebar:
  order: 1
---

`AudioPlayer`クラスを使ってBGMや効果音などのオーディオ再生ができます。
WAVやOgg Vorbisなどの音源ファイルを再生・一時停止・停止・ループ・フェードアウトなど多彩な制御が可能です。

## 基本の使い方

`AudioPlayer`はインスタンスを生成して利用します。

```csharp
// 初期化
var audio = new AudioPlayer();

// 再生
audio.Play(new VorbisAudioSource("assets/bgm.ogg"));

// 停止
audio.Stop();

// 一時停止・再開
audio.Pause();
audio.Resume();
```

## 主なAPI

- `audio.Play(source, loop)`<br/>音源を再生します（loopはループ開始位置、省略可）
- `audio.Stop(time)`<br/>再生を停止します（timeはフェードアウト秒、省略可）
- `audio.Pause()`<br/>一時停止します
- `audio.Resume()`<br/>一時停止を解除します
- `audio.PlayOneShot(source, gain, pitch, pan, followsMasterGain)`<br/>効果音などをその場で再生します（`followsMasterGain`を`true`にすると`audio.Gain`が乗算されます）
- `audio.Gain`<br/>音量（0.0～1.0）
- `audio.Pan`<br/>パン（-1.0～1.0）
- `audio.Pitch`<br/>ピッチ比率
- `audio.IsPlaying`<br/>再生中かどうか
- `audio.IsPausing`<br/>一時停止中かどうか
- `audio.Time`<br/>再生位置（ミリ秒）。値を設定するとその位置へシークします
- `audio.TimeInSamples`<br/>再生位置（サンプル単位）。値を設定するとその位置へシークします
- `audio.Length`<br/>音源の長さ（ミリ秒）
- `audio.StartPlaying`<br/>再生開始イベント
- `audio.StopPlaying`<br/>停止イベント
- `audio.Loop`<br/>ループ時イベント
- `audio.FinishPlaying`<br/>再生終了イベント
- `audio.Dispose()`<br/>破棄します。再生中の単発再生も止まります (`v2.5~`)

## サンプル：BGM再生とイベント

```csharp
private readonly AudioPlayer _audio = new();
private VorbisAudioSource _bgm = new("./assets/amaebi.ogg");

public override void OnStart()
{
    _audio.StartPlaying += (_, _) => console.Print($"BGM STARTED");
    _audio.StopPlaying += (_, _) => console.Print($"BGM STOPPED");
    _audio.Loop += (_, _) => console.Print($"BGM LOOP");
    _audio.FinishPlaying += (_, _) => console.Print($"BGM FINISHED");
    _audio.Play(_bgm, 0);
}
```

## シーク

`Time` または `TimeInSamples` に値を設定すると、再生位置を変更できます。

```csharp
// 30秒地点へシーク
audio.Time = 30000;
```

- 再生していないときに設定した値は、次に `Play` したときの開始位置になります
- `Stop` を呼ぶと再生位置は 0 にリセットされます
- 範囲外の値を設定した場合は、音源の長さの範囲内にクランプされます
- `VorbisAudioSource` で再生位置を前に戻すと、曲の先頭からデコードし直すため、時間がかかることがあります (`v2.5~`)。詳しくは[Ogg Vorbis のデコード](/guide/audio/source#ogg-vorbis-のデコード-v25)を参照してください

## バッファサイズとレイテンシ

`AudioPlayer` は、音声データを小さなかたまり（バッファ）に分けて少し先まで用意しながら出力しています。
このバッファの大きさと数によって、`Play` を呼んでから実際に音が聴こえるまでの遅れ（レイテンシ）が決まります。

- `audio.BufferSize`<br/>1バッファあたりのフレーム数です。デフォルトは 1024（44.1kHz でおよそ 23ms）です
- `audio.BufferCount`<br/>先に用意しておくバッファの数です。デフォルトは 3、最小は 2 です

レイテンシはおよそ「`BufferSize` × `BufferCount` ÷ サンプリング周波数」になります。
どちらも小さくするほど遅れは減りますが、処理が間に合わずに音が途切れやすくなります。

```csharp
// 遅延を減らしたい場合（音が途切れる場合は値を戻してください）
audio.BufferSize = 512;
audio.BufferCount = 2;
```

`BufferSize` と `BufferCount` は、値を設定した時点で出力が再起動され、すぐに反映されます。

現在の出力レイテンシは `audio.Latency` でミリ秒単位で取得できます。
`Time` はこのレイテンシを考慮した「実際に聴こえている位置」を返すため、通常は自分で補正する必要はありません。リズムゲームのタイミング調整などの目安として利用できます。

```csharp
console.Print($"レイテンシ: {audio.Latency:F1}ms");
```

## 破棄と終了時の注意

`AudioPlayer` は、使い終わったら `Dispose` で破棄します。
`Dispose` を呼ばないままアプリを終了すると、Windows では異常終了する場合があります（終了コード `0xC0000409`）。次のどちらかで管理してください。

- `Use<AudioPlayer>()` で DI に登録する。登録したプレイヤーは、アプリの終了時に Promete が自動で破棄します
- `new AudioPlayer()` で自分で作る。アプリを終了する前に、自分で `audio.Dispose()` を呼びます

```csharp
var app = PrometeApp.Create()
    .Use<AudioPlayer>()
    .BuildWithOpenGLDesktop();
```

`Dispose` を呼ぶと、次のように動きます (`v2.5~`)。

- 再生中の `PlayOneShot` と `PlayOneShotAsync` が止まります
- 止まった `PlayOneShotAsync` の待機は、例外にならず正常に完了します
- 再生中に `Dispose` した `PlayAsync` の待機も、正常に完了します
- 破棄した後に `PlayOneShotAsync` を呼ぶと、`ObjectDisposedException` が投げられます。`PlayOneShot` は例外を出さず、何も再生しません

これは標準の OpenAL 出力など、キャンセルに対応した `IAudioProvider` での挙動です (`v2.5~`)。キャンセルに対応していない `IAudioProvider`（ブラウザ版の `WebAudioProvider` など）では、破棄した後も単発再生は鳴り終わるまで続きます。

## ノート

- 再生できるフォーマットはWAV（8/16/24/32bit PCM、32bit float）, Ogg Vorbisなどです
- 効果音再生には `PlayOneShot` を使うと便利です
- 再生中に `Stop` を呼ぶと即時またはフェードアウトで停止します
- イベントで再生状態の変化を検知できます
- `audio.Filters` にディレイやローパスなどのDSPフィルターを追加できます。詳しくは[オーディオフィルター](/guide/audio/filters)を参照してください
