using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.SharedKernel;

public sealed class AggregateRootTests
{
    private readonly record struct TestId(Guid Value) : IStronglyTypedId;

    private sealed record TestEvent(Guid Id) : IDomainEvent;

    private sealed class TestAggregate(TestId id) : AggregateRoot<TestId>(id)
    {
        public void Do() => Raise(new TestEvent(Id.Value));
    }

    private sealed class OtherAggregate(TestId id) : AggregateRoot<TestId>(id);

    [Fact]
    public void Equality_is_by_id_and_type()
    {
        var id = new TestId(Guid.CreateVersion7());

        new TestAggregate(id).ShouldBe(new TestAggregate(id));
        (new TestAggregate(id) == new TestAggregate(id)).ShouldBeTrue();
        new TestAggregate(id).Equals(new OtherAggregate(id)).ShouldBeFalse();
        (new TestAggregate(id) != new TestAggregate(new TestId(Guid.CreateVersion7()))).ShouldBeTrue();
        new TestAggregate(id).GetHashCode().ShouldBe(new TestAggregate(id).GetHashCode());
    }

    [Fact]
    public void Empty_id_is_rejected()
    {
        Should.Throw<ArgumentException>(() => new TestAggregate(default));
    }

    [Fact]
    public void Events_are_collected_and_cleared()
    {
        IAggregateRoot aggregate = new TestAggregate(new TestId(Guid.CreateVersion7()));
        ((TestAggregate)aggregate).Do();

        aggregate.DomainEvents.Count.ShouldBe(1);
        aggregate.ClearDomainEvents();
        aggregate.DomainEvents.ShouldBeEmpty();
    }
}
