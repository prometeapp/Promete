using FluentAssertions;
using Promete.Nodes;

namespace Promete.Test;

public class ContainerChildEventsTests
{
    [Fact]
    public void AddAndInsert_ShouldNotifyAfterParentIsUpdated()
    {
        // Arrange
        var container = new Container<Sprite>();
        var added = new Sprite();
        var inserted = new Sprite();
        var states = new List<(Sprite Child, ContainableNode? Parent, bool IsContained)>();
        container.ChildAdded += child =>
            states.Add((child, child.Parent, container.Contains(child)));

        // Act
        container.Add(added);
        container.Insert(0, inserted);

        // Assert
        states.Should().Equal((added, container, true), (inserted, container, true));
    }

    [Fact]
    public void Remove_ShouldNotifyAfterChildIsDetached()
    {
        // Arrange
        var child = new Sprite();
        var container = new Container { child, new Sprite() };
        var states = new List<(Node Child, ContainableNode? Parent, bool IsContained)>();
        container.ChildRemoved += c => states.Add((c, c.Parent, container.Contains(c)));

        // Act
        var result = container.Remove(child);

        // Assert
        result.Should().BeTrue();
        states.Should().Equal((child, null, false));
    }

    [Fact]
    public void Remove_WithNodeOfAnotherContainer_ShouldNotNotify()
    {
        // Arrange
        var child = new Sprite();
        var owner = new Container { child };
        var other = new Container();
        var removed = new List<Node>();
        owner.ChildRemoved += removed.Add;
        other.ChildRemoved += removed.Add;

        // Act
        var result = other.Remove(child);

        // Assert
        result.Should().BeFalse();
        removed.Should().BeEmpty();
    }

    [Fact]
    public void Clear_ShouldNotifyEachRemovedChildOnce()
    {
        // Arrange
        var first = new Sprite();
        var second = new Sprite();
        var container = new Container { first, second };
        var states = new List<(Node Child, ContainableNode? Parent)>();
        container.ChildRemoved += child => states.Add((child, child.Parent));

        // Act
        container.Clear();

        // Assert
        states.Should().HaveCount(2);
        states.Should().Contain((first, null));
        states.Should().Contain((second, null));
        container.Count.Should().Be(0);
    }

    [Fact]
    public void DestroyedChildren_ShouldBeNotifiedOnceOnNextUpdate()
    {
        // Arrange
        var destroyed1 = new Sprite();
        var survivor = new Sprite();
        var destroyed2 = new Sprite();
        var panel = new Panel();
        panel.Add(destroyed1);
        panel.Add(survivor);
        panel.Add(destroyed2);

        // Act & Assert
        destroyed1.Destroy();
        destroyed2.Destroy();
        panel.Removed.Should().BeEmpty();

        panel.Update();
        panel.Removed.Should().HaveCount(2);
        panel.Removed.Should().Contain((destroyed1, null));
        panel.Removed.Should().Contain((destroyed2, null));
        survivor.Parent.Should().Be(panel);

        panel.Update();
        panel.Removed.Should().HaveCount(2);
    }

    [Fact]
    public void MovingToAnotherContainer_ShouldNotifyOldParentThenNewParent()
    {
        // Arrange
        var child = new Sprite();
        var a = new Container { child };
        var b = new Container();
        var log = new List<(string Event, Node Child, ContainableNode? Parent, bool IsContained)>();
        a.ChildAdded += c => log.Add(("a: added", c, c.Parent, a.Contains(c)));
        a.ChildRemoved += c => log.Add(("a: removed", c, c.Parent, a.Contains(c)));
        b.ChildAdded += c => log.Add(("b: added", c, c.Parent, b.Contains(c)));
        b.ChildRemoved += c => log.Add(("b: removed", c, c.Parent, b.Contains(c)));

        // Act
        b.Add(child);
        a.Insert(0, child);

        // Assert
        log.Should()
            .Equal(
                ("a: removed", child, null, false),
                ("b: added", child, b, true),
                ("b: removed", child, null, false),
                ("a: added", child, a, true)
            );
    }

    [Fact]
    public void AddingInHandlerDuringClear_ShouldKeepAddedChildren()
    {
        // Arrange
        var container = new Container { new Sprite(), new Sprite() };
        var removed = new List<Node>();
        var replacements = new List<Node>();
        container.ChildRemoved += child =>
        {
            removed.Add(child);
            if (removed.Count > 2)
                return;
            var replacement = new Sprite();
            replacements.Add(replacement);
            container.Add(replacement);
        };

        // Act
        container.Clear();

        // Assert
        removed.Should().HaveCount(2);
        container.ToList().Should().Equal(replacements);
    }

    [Fact]
    public void ClearingInHandlerDuringUpdate_ShouldNotifyEachChildOnce()
    {
        // Arrange
        Node[] children = [new Sprite(), new Sprite(), new Sprite(), new Sprite()];
        var container = new Container();
        container.AddRange(children);
        foreach (var child in children[1..])
            child.Destroy();
        var removed = new List<Node>();
        container.ChildRemoved += child =>
        {
            removed.Add(child);
            container.Clear();
        };

        // Act
        container.Update();

        // Assert
        removed.Should().HaveCount(4);
        removed.Should().OnlyHaveUniqueItems();
        container.Count.Should().Be(0);
    }

    [Fact]
    public void ChangingInHandlerWithMultipleSubscribers_ShouldThrowBeforeAnyChange()
    {
        // Arrange
        var first = new Sprite();
        var owned = new Sprite();
        var owner = new Container { owned };
        var destination = new Container();
        var container = new Container();
        var errors = new List<Exception?>();
        var notified = new List<Node>();
        container.ChildAdded += child =>
        {
            if (child != first)
                return;
            errors.Add(Record.Exception(() => container.Add(owned)));
            errors.Add(Record.Exception(() => destination.Add(first)));
            errors.Add(Record.Exception(() => container.Remove(first)));
            errors.Add(Record.Exception(() => container.Clear()));
        };
        container.ChildAdded += notified.Add;

        // Act
        container.Add(first);

        // Assert
        errors.Should().HaveCount(4);
        errors.Should().OnlyContain(e => e is InvalidOperationException);
        notified.Should().Equal(first);
        first.Parent.Should().Be(container);
        container.Contains(first).Should().BeTrue();
        owned.Parent.Should().Be(owner);
        owner.Contains(owned).Should().BeTrue();
        destination.Count.Should().Be(0);

        // 通知が終われば、再び変更できる
        container.Remove(first).Should().BeTrue();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void AddingMovingChildElsewhereInHandler_ShouldThrowAndKeepItThere(
        bool useInsert,
        bool returnsToOldParent
    )
    {
        // Arrange
        var child = new Sprite();
        var oldParent = new Container { child };
        var newParent = new Container();
        var destination = returnsToOldParent ? oldParent : new Container();
        var isTaken = false;
        oldParent.ChildRemoved += c =>
        {
            if (isTaken)
                return;
            isTaken = true;
            destination.Add(c);
        };
        var added = new List<Node>();
        newParent.ChildAdded += added.Add;

        // Act
        var act = () =>
        {
            if (useInsert)
                newParent.Insert(0, child);
            else
                newParent.Add(child);
        };

        // Assert
        act.Should().Throw<InvalidOperationException>();
        child.Parent.Should().Be(destination);
        destination.ToList().Should().Equal(child);
        newParent.Count.Should().Be(0);
        added.Should().BeEmpty();
    }

    [Fact]
    public void ChangingInHookWithMultipleSubscribers_ShouldBeAllowedOutsideOfEvent()
    {
        // Arrange
        var child = new Sprite();
        var container = new RefillingContainer { child };
        var removed1 = new List<Node>();
        var removed2 = new List<Node>();
        container.ChildRemoved += removed1.Add;
        container.ChildRemoved += removed2.Add;

        // Act
        container.Remove(child);

        // Assert
        container.Count.Should().Be(2);
        removed1.Should().Equal(child);
        removed2.Should().Equal(child);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DestroyedContainer_ShouldNotNotifyRemovedChildren(bool hasParent)
    {
        // Arrange
        var child = new Sprite();
        var container = new Container { child };
        var root = new Container();
        if (hasParent)
            root.Add(container);
        var removed = new List<Node>();
        container.ChildRemoved += removed.Add;

        // Act & Assert
        container.Destroy();
        removed.Should().BeEmpty();
        container.Contains(child).Should().BeTrue();

        if (hasParent)
            root.Update();
        else
            container.Update();
        removed.Should().BeEmpty();
        container.Count.Should().Be(0);
        child.Parent.Should().BeNull();
    }

    /// <summary>
    /// 子ノードを外に公開しない、ContainableNode の直接の派生クラスです。
    /// </summary>
    private sealed class Panel : ContainableNode
    {
        public List<(Node Child, ContainableNode? Parent)> Removed { get; } = [];

        public new void Add(Node node) => base.Add(node);

        protected override void OnChildRemoved(Node child)
        {
            base.OnChildRemoved(child);
            Removed.Add((child, child.Parent));
        }
    }

    /// <summary>
    /// 子ノードが外れるたびに、イベントの発火の前と後で1つずつ子ノードを足すコンテナです。
    /// </summary>
    private sealed class RefillingContainer : Container
    {
        protected override void OnChildRemoved(Node child)
        {
            Add(new Sprite());
            base.OnChildRemoved(child);
            Add(new Sprite());
        }
    }
}
