namespace ProgLab.Shared.Enums;

/// <summary>[FİNAL] Karmaşıklık sınıfı. Beklenen ve ölçülen değerler aynı enum'u kullanır. Değerler değiştirilmemelidir.</summary>
public enum ComplexityClass : short
{
    Constant = 1,      // O(1)
    Logarithmic = 2,   // O(log n)
    Linear = 3,        // O(n)
    Linearithmic = 4,  // O(n log n)
    Quadratic = 5,     // O(n²)
    Cubic = 6,         // O(n³)
    Exponential = 7    // O(2ⁿ)
}

/// <summary>[F6] Sınıfın Big-O gösterimi (sunucu ve istemciler aynı metni kullanır).</summary>
public static class ComplexityClassText
{
    public static string ToBigO(this ComplexityClass value) => value switch
    {
        ComplexityClass.Constant => "O(1)",
        ComplexityClass.Logarithmic => "O(log n)",
        ComplexityClass.Linear => "O(n)",
        ComplexityClass.Linearithmic => "O(n log n)",
        ComplexityClass.Quadratic => "O(n²)",
        ComplexityClass.Cubic => "O(n³)",
        ComplexityClass.Exponential => "O(2ⁿ)",
        _ => value.ToString()
    };
}
