---
title: Container
description: 複数のノードをグループ化して管理するContainerノードの使用方法について解説します。
sidebar:
  order: 9
---

`Container`は、複数のノードをグループ化して管理するためのノードです。階層構造を形成し、子ノードの変形（位置、回転、スケール）を一括で制御できます。ゲーム内のオブジェクト、UI要素、エフェクトなどの管理に不可欠なノードです。

## コンテナの作成と子ノードの追加

```csharp title="基本的なコンテナの使用"
public class GameScene : Scene
{
    public override void OnStart()
    {
        // コンテナを作成
        var gameObjectGroup = new Container();

        // 子ノードを追加
        var sprite = new Sprite(playerTexture);
        var healthBar = new Text("HP: 100", Font.GetDefault(), Color.Red);

        gameObjectGroup.Add(sprite);
        gameObjectGroup.Add(healthBar);

        // 複数のノードを一度に追加
        gameObjectGroup.AddRange(sprite, healthBar);

        // シーンに追加
        Root.Add(gameObjectGroup);
    }
}
```

## 階層構造と変形の継承

### 親子関係

子ノードは親ノードの変形（位置、回転、スケール）を継承します：

```csharp title="変形の継承"
// 親コンテナ
var parent = new Container()
    .Location(200, 100)
    .Scale(2.0f)
    .Angle(30.Degrees);

// 子ノード（親からの相対座標で配置）
var child1 = new Sprite(texture)
    .Location(50, 0);    // 親から右に50ピクセル

var child2 = new Sprite(texture)
    .Location(0, 50);    // 親から下に50ピクセル

parent.AddRange(child1, child2);
Root.Add(parent);

// 結果:
// child1の実際の位置: (200 + 50*2, 100 + 0*2) = (300, 100)
// child2の実際の位置: (200 + 0*2, 100 + 50*2) = (200, 200)
// 両方とも2倍のスケールで30度回転
```

### 絶対座標と相対座標

```csharp title="座標系の理解"
var container = new Container().Location(100, 100);
var child = new Sprite(texture).Location(50, 50);

container.Add(child);

// 相対座標（コンテナ内での位置）
var relativePos = child.Location; // (50, 50)

// 絶対座標（画面上の実際の位置）
var absolutePos = child.AbsoluteLocation; // (150, 150)
```

`AbsoluteLocation`、`AbsoluteScale`、`AbsoluteAngle` は、親の位置・回転・スケール・ピボットをすべて反映した値を返します `v2.3.1~`。
親が反転 (負のスケール) していれば `AbsoluteScale` も負になり、`AbsoluteAngle` の向きも反転します。
また、`AbsoluteAngle` は -180° 〜 180° に正規化されます。

`AbsoluteLocation` はピボット点の座標であり、ピクセルスナップは適用されません。

:::note
`v2.3` 以前は、親の回転・ピボット・反転が反映されませんでした。
:::

## サイズの自動調整 `v2.4~`

`AutoSize` プロパティを `true` にすると、`Container` の `Size` (`Width`, `Height`) が、子ノードの位置とサイズに合わせて自動で決まります。

```csharp title="AutoSize の使用"
var container = new Container { AutoSize = true };
container.Add(new Sprite(texture1).Location(0, 0));
container.Add(new Sprite(texture2).Location(100, 50));

// 子ノードがすべて収まる大きさになる
Console.WriteLine(container.Size);
```

- サイズは、`Container` の原点 (左上) から、子ノードが占める範囲の右下端までです
- 子ノードの回転・スケール・ピボットも考慮します。回転している場合は、回転後の矩形を囲む外接矩形で計算します
- 子ノードがない場合は `(0, 0)` です。非表示 (`IsVisible = false`) の子ノードも計算に含まれます
- 子ノードの追加・削除や、子ノードの位置・サイズなどの変更は、自動的に反映されます。入れ子の `AutoSize` コンテナも連鎖して更新されます
- `AutoSize` が有効な間、`Size` / `Width` / `Height` への代入は無視されます

独自のノードを作る場合は、サイズに影響するプロパティが変わったときに `NotifyLayoutChanged()` を呼んでください。詳しくは[カスタムノード](/guide/extends/nodes#レイアウトの変更を通知する)を参照してください。

## トリムモード

`IsTrimmable` プロパティを `true` に設定すると、`Container` はトリムモードで動作します。

トリムモードになっていると、子要素の、 `Container` の外にはみ出た部分が切り抜かれます。
スクロール可能なUIなどに利用できます。

切り抜く範囲は、`Container` の `Size` で決まる矩形を画面上の座標へ変換した外接矩形です。
`Pivot` を設定していても、負のスケール (反転した親の中など) でも、見た目どおりの範囲で切り抜かれます。
回転している場合は、回転後の矩形を囲む外接矩形になります。 `(v2.3.1~)`

## 子ノードの型を固定する `v2.5~`

`Container<T>` は、子ノードの型を `T` に固定したコンテナです。`T` には `Node` の派生型を指定します。描画・トリム・`AutoSize` の動作は `Container` と同じです。

```csharp title="Container<T> の作成"
var enemies = new Container<Enemy>
{
    new Enemy(texture).Location(0, 0),
    new Enemy(texture).Location(64, 0),
};

// Setup API の Children でも追加できる
var bullets = new Container<Bullet>()
    .Children(new Bullet(texture), new Bullet(texture))
    .Name("bullets");
```

子ノードを `foreach` で列挙すると、要素の型は `T` になります。`Enemy` 固有のメンバーをキャストなしで使えます。

```csharp title="foreach で型付きの要素を使う"
foreach (var enemy in enemies)
{
    enemy.TakeDamage(10); // Enemy のメソッドを直接呼べる
}
```

`T` 以外のノードを追加しようとするとコンパイルエラーになります。

```csharp title="T 以外は追加できない"
enemies.Add(new Sprite(texture)); // コンパイルエラー
```

:::caution
`Container<T>` は `Container` の派生ではありません。`Container` 型の変数や引数には渡せません。子ノードを読み取るだけの処理なら、引数の型を `IEnumerable<Node>` にすると、どちらも渡せます。
:::

`Children` 拡張メソッドは、`Container` とその派生クラスでは元の型をそのまま返します。`Container<T>` を継承した独自クラスで `.Children(...)` を呼ぶと、戻り値の型は独自クラスではなく `Container<T>` になります。独自クラスの型を保ちたい場合は、`Children` を使わずに `Add` / `AddRange` を呼んでください。

## コレクション操作

### IEnumerableサポート

ContainerはIEnumerableを実装しているため、様々なコレクション操作が可能です。

```csharp title="コレクション操作"
var container = new Container();

// ノードを追加
container.AddRange(sprite1, sprite2, sprite3);

// foreach文で反復処理
foreach (var child in container)
{
    child.IsVisible = true;
}

// LINQを使用
var sprites = container.OfType<Sprite>().ToList();
var visibleNodes = container.Where(n => n.IsVisible).ToList();

// インデックスでアクセス
var firstChild = container[0];
var childCount = container.Count;

// 特定のノードの存在確認
bool hasSprite = container.Contains(sprite1);
```

### ノードの管理

```csharp title="ノード管理の例"
var container = new Container();

// 追加
container.Add(newNode);
container.Insert(0, firstNode); // 先頭に挿入

// 削除
container.Remove(specificNode);
container.RemoveAt(0); // インデックスで削除
container.Clear(); // 全削除

// 検索
var nodeByName = container.FirstOrDefault(n => n.Name == "PlayerSprite");
var allSprites = container.OfType<Sprite>();
```

## 子ノードの追加・削除を通知する `v2.5~`

`Container` と `Container<T>` には、子ノードが追加・削除されたことを知らせる `ChildAdded` と `ChildRemoved` イベントがあります。
追加された子ノードだけに処理をしたいときや、外側の一覧や表示を子ノードの増減に合わせて更新したいときに使えます。

```csharp title="子ノードの増減を購読する"
var enemies = new Container<Enemy>();

enemies.ChildAdded += enemy =>
{
    Console.WriteLine($"敵が追加された: {enemy.Name}");
};

enemies.ChildRemoved += enemy =>
{
    Console.WriteLine($"敵が外れた: {enemy.Name}");
};

enemies.Add(new Enemy(texture)); // ChildAdded が呼ばれる
```

イベントは、子ノードが実際に増減したときだけ発生します。通知されるのは次の操作です。

- `Add` / `AddRange` / `Insert` による追加。通知の時点で、子ノードは `Parent` がそのコンテナを指した状態になっています
- `Remove` / `RemoveAt` による削除。通知の時点で、子ノードは `Parent` が `null` になっています
- `Clear` による全削除。外れた子ノードの数だけ、1つずつ `ChildRemoved` が発生します
- 別のコンテナへの付け替え。元のコンテナで `ChildRemoved` が発生し、そのあと新しいコンテナで `ChildAdded` が発生します
- 子ノードの破棄。破棄された子ノードは次の `Update` のときにコンテナから外れ、そのとき `ChildRemoved` が発生します。`Destroy()` を呼んだ時点では通知されません

コンテナに含まれない子ノードを `Remove` に渡した場合は、何も通知されず `false` が返ります。

:::note
破棄されたコンテナは、子ノードが外れても通知しません。コンテナ自身が破棄されたときは、`ChildRemoved` で後片付けされないことに注意してください。
:::

### 通知の中で子ノードを増減する

`ChildAdded` や `ChildRemoved` の処理の中で、同じコンテナの子ノードを追加・削除できます。ただし、購読者が2つ以上いるイベントの発生中は、子ノードを増減すると `InvalidOperationException` が投げられます。購読者が1つだけなら問題なく増減できます。

付け替えで呼ばれた `ChildRemoved` の中で、その子ノードを別のコンテナへ追加したり元のコンテナへ戻したりすると、付け替えの `Add` / `Insert` が `InvalidOperationException` を投げます。子ノードは通知の処理で入れられた場所に残ります。
