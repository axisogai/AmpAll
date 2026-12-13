using AmpAll.Ir.Dsp;

var passed = 0;

Run("delta IR reproduces input", () =>
{
    var convolver = new FirConvolver([1f]);
    float[] input = [0.25f, -0.5f, 1f, 0f];
    float[] output = new float[input.Length];
    convolver.Process(input, output);
    AssertSequence(input, output);
});

Run("two-tap IR produces expected impulse response", () =>
{
    var convolver = new FirConvolver([1f, 0.5f]);
    float[] input = [1f, 0f, 0f];
    float[] output = new float[input.Length];
    convolver.Process(input, output);
    AssertSequence([1f, 0.5f, 0f], output);
});

Run("state is preserved across blocks", () =>
{
    var convolver = new FirConvolver([1f, 0.25f, -0.125f]);
    float[] first = [1f, 0f];
    float[] second = [0f, 0f];
    float[] firstOutput = new float[first.Length];
    float[] secondOutput = new float[second.Length];
    convolver.Process(first, firstOutput);
    convolver.Process(second, secondOutput);
    AssertSequence([1f, 0.25f], firstOutput);
    AssertSequence([-0.125f, 0f], secondOutput);
});

Run("reset clears convolution history", () =>
{
    var convolver = new FirConvolver([1f, 0.5f]);
    float[] input = [1f];
    float[] output = new float[1];
    convolver.Process(input, output);
    convolver.Reset();
    convolver.Process([0f], output);
    AssertNear(0f, output[0]);
});

Run("empty IR is rejected", () =>
{
    AssertThrows<ArgumentException>(() => _ = new FirConvolver([]));
});

Run("non-finite IR coefficient is rejected", () =>
{
    AssertThrows<ArgumentException>(() => _ = new FirConvolver([float.NaN]));
});

Run("IR above configured maximum is rejected", () =>
{
    AssertThrows<ArgumentOutOfRangeException>(() => _ = new FirConvolver([1f, 0.5f], maximumTaps: 1));
});

Run("short output buffer is rejected", () =>
{
    var convolver = new FirConvolver([1f]);
    AssertThrows<ArgumentException>(() => convolver.Process([1f, 0f], new float[1]));
});

Console.WriteLine($"\n{passed} DSP self-tests passed.");

void Run(string name, Action test)
{
    test();
    passed++;
    Console.WriteLine($"PASS {name}");
}

static void AssertSequence(ReadOnlySpan<float> expected, ReadOnlySpan<float> actual)
{
    if (expected.Length != actual.Length)
        throw new InvalidOperationException($"Length mismatch: expected {expected.Length}, actual {actual.Length}.");

    for (var i = 0; i < expected.Length; i++)
        AssertNear(expected[i], actual[i]);
}

static void AssertNear(float expected, float actual)
{
    if (MathF.Abs(expected - actual) > 1e-6f)
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
}

static void AssertThrows<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
