---
title: オーディオソース
description: PrometeのIAudioSourceによる音源データの扱い・主なAPI・サンプル・注意点を解説します。
sidebar:
  order: 2
---

オーディオソースは、Prometeにおける音源データを扱う概念です。

WAV形式であれば `WaveAudioSource` クラス、Ogg Vorbis形式であれば `VorbisAudioSource` クラスが対応しており、インスタンス生成時に音声ファイルを読み込みます。

読み込んだオーディオソースは `AudioPlayer` クラスで再生できます。

標準でサポートされている形式は以下の通りです：
- WAV（WaveAudioSource）
- Ogg Vorbis（VorbisAudioSource）

必要に応じて独自のオーディオソースを実装することも可能です。

## 基本の使い方

```csharp
// WAVファイルの読み込み
var wav = new WaveAudioSource("assets/se.wav");

// Ogg Vorbisファイルの読み込み
var ogg = new VorbisAudioSource("assets/bgm.ogg");

// AudioPlayerで再生
var audio = new AudioPlayer();
audio.Play(ogg);
```

## Ogg Vorbis のデコード `v2.5~`

`VorbisAudioSource` は、曲全体を前もってデコードしません。
再生に必要な分だけを、再生しながら少しずつデコードします。
そのため、読み込みはすぐ終わり、メモリもファイルの大きさ程度しか使いません。
`Stream` から作った場合は、作った時点でストリームを最後まで読み、閉じます。

ループ再生も、ループ開始位置から途切れずに続きます。
ループ開始位置までのデコードを、再生している間に済ませておくためです。

ただし、再生位置を**前に戻す**ときは、曲の先頭からその位置までデコードし直します。
長い曲の終わり近くで `audio.Time` を減らすと、その場で数百ミリ秒ほどかかることがあります。
先へ進める場合や、ループの巻き戻しでは起きません。

1 つの `VorbisAudioSource` を、複数の `AudioPlayer` で同時に再生するのは避けてください。
音は正しく鳴りますが、後ろを再生している方が読むたびに先頭からデコードし直すため、とても重くなります。
同じ曲を同時に鳴らしたいときは、それぞれに `VorbisAudioSource` を作ってください。

:::note
v2.4 までの `VorbisAudioSource` は、読み込み時に曲全体を別スレッドでデコードしていました。
v2.5 からは `IsLoadingFinished` は常に `true`、`LoadedSize` は常に全体のサンプル数を返します。
読み込みの完了を待つコードは、そのままでも動きますが、不要になりました。
:::

## 主なAPI

- `Frames`<br/>合計フレーム数（1フレームは全チャンネル分のサンプルをまとめた単位です。未確定・無限ストリームの場合はnull）
- `Channels`<br/>チャンネル数（1=モノラル, 2=ステレオ）
- `SampleRate`<br/>サンプリング周波数（Hz）
- `FillSamples(buffer, offsetFrames)`<br/>チャンネルインターリーブ形式のfloat PCM（範囲は-1.0～1.0）をバッファに読み込む

## サンプル：効果音の再生

```csharp
var se = new WaveAudioSource("assets/se.wav");
audio.PlayOneShot(se);
```
