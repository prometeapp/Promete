using System;
using System.Collections.Generic;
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
    private int _notificationLockDepth;
    private readonly Dictionary<Node, int> _membershipStamps = new(
        ReferenceEqualityComparer.Instance
    );
    private int _attachCount;

    [Obsolete(
        "ContainableNode.IsTrimmable は非推奨になりました。代わりに Container または Container<T> の IsTrimmable を使用してください。"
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

        var startStamp = _attachCount;
        foreach (var child in children.Where(c => c.IsDestroyed).ToArray())
            DetachChild(child, startStamp);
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

    /// <summary>
    /// 子ノードが追加されたあとに呼ばれます。上書きする場合は base を呼んでください。 (v2.5~)
    /// base を呼ばないと、<see cref="Container{T}.ChildAdded"/> が発火しません。
    /// </summary>
    /// <param name="child">追加された子ノード</param>
    protected virtual void OnChildAdded(Node child) { }

    /// <summary>
    /// 子ノードが外れたあとに呼ばれます。上書きする場合は base を呼んでください。 (v2.5~)
    /// base を呼ばないと、<see cref="Container{T}.ChildRemoved"/> が発火しません。
    /// </summary>
    /// <param name="child">外れた子ノード</param>
    protected virtual void OnChildRemoved(Node child) { }

    protected void Add(Node node)
    {
        PrepareToAttach(node);
        DetachFromOldParent(node);

        node.Parent = this;
        children.Add(node);
        _membershipStamps[node] = ++_attachCount;
        node.UpdateModelMatrix();
        NotifyChildAdded(node);
    }

    protected bool Remove(Node node)
    {
        ThrowIfNotifying();
        var index = IndexOfChild(node);
        if (index < 0)
            return false;
        node.Parent = null;
        children.RemoveAt(index);
        _membershipStamps.Remove(node);
        NotifyChildRemoved(node);
        return true;
    }

    protected void Clear()
    {
        ThrowIfNotifying();
        var startStamp = _attachCount;
        foreach (var child in children.ToArray())
            DetachChild(child, startStamp);
        SortChildrenIfNeeded();
    }

    protected void Insert(int index, Node node)
    {
        PrepareToAttach(node);
        DetachFromOldParent(node);

        children.Insert(index, node);
        _membershipStamps[node] = ++_attachCount;
        node.Parent = this;
        node.UpdateModelMatrix();
        NotifyChildAdded(node);
    }

    /// <summary>
    /// 子ノードの通知を発火中の間、そのイベントの購読者が2つ以上のときに、子ノードの増減を禁止します。
    /// </summary>
    internal void ThrowIfNotifying()
    {
        if (_notificationLockDepth > 0)
        {
            throw new InvalidOperationException(
                "購読者が2つ以上のイベントの発火中に、子ノードを追加・削除することはできません。"
            );
        }
    }

    internal void RunWithNotificationLock(Action notify)
    {
        _notificationLockDepth++;
        try
        {
            notify();
        }
        finally
        {
            _notificationLockDepth--;
        }
    }

    private void PrepareToAttach(Node node)
    {
        if (node == this)
        {
            throw new ArgumentException(
                "ノードの子要素に自分自身を追加することはできません。",
                nameof(node)
            );
        }

        ThrowIfNotifying();
        node.Parent?.ThrowIfNotifying();
    }

    private void DetachFromOldParent(Node node)
    {
        var oldParent = node.Parent;
        if (oldParent is null)
            return;

        if (!oldParent.Remove(node))
            node.Parent = null;

        if (node.Parent is not null)
        {
            throw new InvalidOperationException(
                "通知の処理で子ノードが別のコンテナに追加されたため、追加できません。"
            );
        }
    }

    private int IndexOfChild(Node node)
    {
        for (var i = 0; i < children.Count; i++)
        {
            if (ReferenceEquals(children[i], node))
                return i;
        }
        return -1;
    }

    private void DetachChild(Node child, int startStamp)
    {
        if (_membershipStamps.GetValueOrDefault(child) > startStamp)
            return;
        var index = IndexOfChild(child);
        if (index < 0)
            return;
        ThrowIfNotifying();
        child.Parent = null;
        children.RemoveAt(index);
        _membershipStamps.Remove(child);
        NotifyChildRemoved(child);
    }

    private void NotifyChildAdded(Node child)
    {
        if (IsDestroyed)
            return;
        OnChildAdded(child);
    }

    private void NotifyChildRemoved(Node child)
    {
        if (IsDestroyed)
            return;
        OnChildRemoved(child);
    }

    protected override void OnDestroy()
    {
        foreach (var child in children)
            child.Destroy();
    }
}
