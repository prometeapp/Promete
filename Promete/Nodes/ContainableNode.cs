using System;
using System.Collections.ObjectModel;
using System.Linq;
using Promete.Graphics.Rendering;

#pragma warning disable CS0618 // 型またはメンバーが旧型式です

namespace Promete.Nodes;

/// <summary>
/// 子ノードを含められる抽象ノードクラスです。
/// </summary>
public abstract class ContainableNode : Node
{
#pragma warning disable SA1401 // Fields should be private (legacy non-private fields; see code review backlog)
    [Obsolete(
        "直接このフィールドは操作しないでください。代わりにAdd, Remove, Clear, Insertを使用してください。"
    )]
    protected readonly ObservableCollection<Node> children = [];

    private bool _isSortingRequested = true;

    [Obsolete(
        "ContainableNode.IsTrimmable は非推奨になりました。代わりに Container または TypedContainer<T> の IsTrimmable を使用してください。"
    )]
    protected internal bool IsTrimmable;

    protected internal Node[] SortedChildren = [];
#pragma warning restore SA1401

    protected ContainableNode()
    {
        children.CollectionChanged += (_, _) =>
        {
            RequestSorting();
            OnChildLayoutChanged(null);
        };
    }

    /// <summary>
    /// 子ノードの増減、または子ノードのレイアウトに影響するプロパティの変化が起きたときに呼ばれます。
    /// </summary>
    /// <param name="child">変化した子ノード。子ノードの増減の場合は null。</param>
    internal virtual void OnChildLayoutChanged(Node? child) { }

    /// <summary>
    /// ノードのソートを要求します。要求された場合、次のUpdateフレームでソートが行われます。
    /// </summary>
    public void RequestSorting()
    {
        _isSortingRequested = true;
    }

    internal override void Update()
    {
        SortChildrenIfNeeded();
        base.Update();
        for (var i = 0; i < SortedChildren.Length; i++)
        {
            if (children.Count <= i)
                break;
            children[i].Update();
        }

        for (var i = children.Count - 1; i >= 0; i--)
        {
            if (!children[i].IsDestroyed)
                continue;
            children.RemoveAt(i);
        }
    }

    internal override void BeforeRender()
    {
        base.BeforeRender();
        foreach (var child in SortedChildren)
        {
            if (!child.IsVisible || child.IsDestroyed)
                continue;
            child.BeforeRender();
        }
    }

    public override void Collect(RenderCommandQueue queue, RenderContext ctx)
    {
        foreach (var child in SortedChildren)
        {
            if (!child.IsVisible || child.IsDestroyed)
                continue;
            child.Collect(queue, ctx);
        }
    }

    protected override void OnPreRender()
    {
        SortChildrenIfNeeded();
    }

    protected internal override void UpdateModelMatrix()
    {
        base.UpdateModelMatrix();
        foreach (var child in children)
            child.UpdateModelMatrix();
    }

    protected void SortChildrenIfNeeded()
    {
        if (!_isSortingRequested)
            return;
        SortedChildren = children.OrderBy(c => c.ZIndex).ToArray();
        _isSortingRequested = false;
    }

    protected void Add(Node node)
    {
        if (node == this)
        {
            throw new ArgumentException(
                "ノードの子要素に自分自身を追加することはできません。",
                nameof(node)
            );
        }

        node.Parent?.Remove(node);

        node.Parent = this;
        children.Add(node);
        node.UpdateModelMatrix();
    }

    protected bool Remove(Node node)
    {
        node.Parent = null;
        return children.Remove(node);
    }

    protected void Clear()
    {
        foreach (var child in children)
            child.Parent = null;
        children.Clear();
        SortedChildren = [];
    }

    protected void Insert(int index, Node node)
    {
        if (node == this)
        {
            throw new ArgumentException(
                "ノードの子要素に自分自身を追加することはできません。",
                nameof(node)
            );
        }

        node.Parent?.Remove(node);

        children.Insert(index, node);
        node.Parent = this;
        node.UpdateModelMatrix();
    }

    protected override void OnDestroy()
    {
        foreach (var child in children)
            child.Destroy();
    }
}
