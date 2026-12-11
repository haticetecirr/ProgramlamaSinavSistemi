namespace ProgLab.Runner.Tests;

/// <summary>[F5] Karmaşıklığı bilinen örnek C çözümleri (FT-11 – FT-14 ve kalibrasyon).</summary>
public static class ComplexitySamples
{
    /// <summary>FT-11: doğrusal arama. Sayılar tek tek okunur, dizi tutulmaz: zaman O(n), bellek O(1).</summary>
    public const string LinearSearch = """
        #include <stdio.h>
        int main(void) {
            int n, x, i, found = -1;
            if (scanf("%d", &n) != 1) return 1;
            for (i = 0; i < n; i++) {
                if (scanf("%d", &x) != 1) return 1;
                if (found < 0 && x == 12345) found = i;
            }
            printf("%d\n", found);
            return 0;
        }
        """;

    /// <summary>FT-12: kabarcık sıralama. Zaman O(n²), bellek O(n).</summary>
    public const string BubbleSort = """
        #include <stdio.h>
        #include <stdlib.h>
        int main(void) {
            int n, i, j;
            if (scanf("%d", &n) != 1) return 1;
            int *a = malloc(sizeof(int) * (n > 0 ? n : 1));
            for (i = 0; i < n; i++) if (scanf("%d", &a[i]) != 1) return 1;
            for (i = 0; i < n; i++)
                for (j = 0; j + 1 < n - i; j++)
                    if (a[j] > a[j + 1]) { int t = a[j]; a[j] = a[j + 1]; a[j + 1] = t; }
            long long sum = 0;
            for (i = 0; i < n; i += 97) sum += a[i];
            printf("%d %d %lld\n", a[0], a[n - 1], sum);
            free(a);
            return 0;
        }
        """;

    /// <summary>FT-13: birleştirme sıralaması. Zaman O(n log n), ek bellek O(n).</summary>
    public const string MergeSort = """
        #include <stdio.h>
        #include <stdlib.h>
        static int *tmp;
        static void sort(int *a, int lo, int hi) {
            if (hi - lo < 2) return;
            int mid = (lo + hi) / 2, i = lo, j = mid, k = lo;
            sort(a, lo, mid); sort(a, mid, hi);
            while (i < mid && j < hi) tmp[k++] = a[i] <= a[j] ? a[i++] : a[j++];
            while (i < mid) tmp[k++] = a[i++];
            while (j < hi) tmp[k++] = a[j++];
            for (k = lo; k < hi; k++) a[k] = tmp[k];
        }
        int main(void) {
            int n, i;
            if (scanf("%d", &n) != 1) return 1;
            int *a = malloc(sizeof(int) * (n > 0 ? n : 1));
            tmp = malloc(sizeof(int) * (n > 0 ? n : 1));
            for (i = 0; i < n; i++) if (scanf("%d", &a[i]) != 1) return 1;
            sort(a, 0, n);
            long long sum = 0;
            for (i = 0; i < n; i += 97) sum += a[i];
            printf("%d %d %lld\n", a[0], a[n - 1], sum);
            free(a); free(tmp);
            return 0;
        }
        """;

    /// <summary>O(1): formülle toplam (SingleN).</summary>
    public const string ConstantFormula = """
        #include <stdio.h>
        int main(void) {
            long long n;
            if (scanf("%lld", &n) != 1) return 1;
            printf("%lld\n", n * (n + 1) / 2);
            return 0;
        }
        """;

    /// <summary>
    /// FT-14: gürültülü program. Süresi n'e değil saate bağlı rastgele bir döngüye bağlıdır;
    /// ölçümler hiçbir modele uymaz, sonuç "Belirlenemedi" olmalıdır.
    /// </summary>
    public const string Noisy = """
        #include <stdio.h>
        #include <time.h>
        int main(void) {
            long long n, i, s = 0;
            if (scanf("%lld", &n) != 1) return 1;
            unsigned r = (unsigned)clock() * 2654435761u ^ (unsigned)time(NULL) ^ (unsigned)(n * 40503);
            r ^= r >> 13; r *= 2246822519u; r ^= r >> 16;
            long long loops = (long long)(r % 60u) * 1000000LL;
            for (i = 0; i < loops; i++) s += i ^ (s >> 3);
            printf("%lld\n", s & 1);
            return 0;
        }
        """;
}
