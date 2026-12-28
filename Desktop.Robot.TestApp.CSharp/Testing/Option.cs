namespace RobotTestApp.Testing;

public readonly struct Option<T>
{
    public bool HasValue { get; }
    private readonly T _value;

    public T Value => HasValue ? _value : throw new InvalidOperationException("Option has no value");

    private Option(bool hasValue, T value)
    {
        HasValue = hasValue;
        _value = value;
    }

    public static Option<T> Some(T value) => new(true, value);
    public static Option<T> None() => new(false, default!);
}
