namespace Smart.Resolver;

using Smart.Resolver.Builders;

public sealed class DefaultValueTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void DefaultOfStructIsPassedWithoutRunningConstructor(bool emit, bool embedding)
    {
        using var resolver = CreateResolver<StructConsumer>(emit, embedding);

        var obj = resolver.Get<StructConsumer>();

        Assert.Equal(0, obj.Value.X);
        Assert.Equal(Guid.Empty, obj.Id);
        Assert.False(obj.Cancel.CanBeCanceled);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void ConstantIsPassed(bool emit, bool embedding)
    {
        using var resolver = CreateResolver<ConstantConsumer>(emit, embedding);

        var obj = resolver.Get<ConstantConsumer>();

        Assert.Equal(5, obj.Number);
        Assert.Equal("text", obj.Text);
        Assert.Equal(DayOfWeek.Monday, obj.Day);
        Assert.Equal(1.5m, obj.Amount);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void NullableIsPassed(bool emit, bool embedding)
    {
        using var resolver = CreateResolver<NullableConsumer>(emit, embedding);

        var obj = resolver.Get<NullableConsumer>();

        Assert.Equal(DayOfWeek.Monday, obj.Day);
        Assert.Equal(5, obj.Number);
        Assert.Null(obj.Empty);
        Assert.Null(obj.Text);
    }

    private static SmartResolver CreateResolver<T>(bool emit, bool embedding)
        where T : class
    {
        var config = new ResolverConfig();
        config.UseFactoryBuilder(emit ? new EmitFactoryBuilder { UseConstantEmbedding = embedding } : new ReflectionFactoryBuilder());
        config.Bind<T>().ToSelf();
        return config.ToResolver();
    }

    public readonly record struct ConstructorStruct
    {
        public ConstructorStruct()
        {
            X = 1;
        }

        public int X { get; }
    }

    public sealed class StructConsumer(ConstructorStruct value = default, Guid id = default, CancellationToken cancel = default)
    {
        public ConstructorStruct Value { get; } = value;

        public Guid Id { get; } = id;

        public CancellationToken Cancel { get; } = cancel;
    }

    public sealed class ConstantConsumer(int number = 5, string text = "text", DayOfWeek day = DayOfWeek.Monday, decimal amount = 1.5m)
    {
        public int Number { get; } = number;

        public string Text { get; } = text;

        public DayOfWeek Day { get; } = day;

        public decimal Amount { get; } = amount;
    }

    public sealed class NullableConsumer(DayOfWeek? day = DayOfWeek.Monday, int? number = 5, DayOfWeek? empty = null, string? text = null)
    {
        public DayOfWeek? Day { get; } = day;

        public int? Number { get; } = number;

        public DayOfWeek? Empty { get; } = empty;

        public string? Text { get; } = text;
    }
}
