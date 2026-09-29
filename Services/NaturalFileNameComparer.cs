namespace WatermarkApp.Services;

public sealed class NaturalFileNameComparer : IComparer<string>
{
    public static NaturalFileNameComparer Instance { get; } = new();

    private NaturalFileNameComparer()
    {
    }

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        string a = Path.GetFileName(x);
        string b = Path.GetFileName(y);

        int ia = 0;
        int ib = 0;

        while (ia < a.Length && ib < b.Length)
        {
            char ca = a[ia];
            char cb = b[ib];

            if (char.IsDigit(ca) && char.IsDigit(cb))
            {
                int startA = ia;
                int startB = ib;

                while (ia < a.Length && char.IsDigit(a[ia])) ia++;
                while (ib < b.Length && char.IsDigit(b[ib])) ib++;

                ReadOnlySpan<char> rawA = a.AsSpan(startA, ia - startA);
                ReadOnlySpan<char> rawB = b.AsSpan(startB, ib - startB);

                ReadOnlySpan<char> numA = TrimLeadingZeroes(rawA);
                ReadOnlySpan<char> numB = TrimLeadingZeroes(rawB);

                int lengthCompare = numA.Length.CompareTo(numB.Length);
                if (lengthCompare != 0) return lengthCompare;

                int numberCompare = numA.SequenceCompareTo(numB);
                if (numberCompare != 0) return numberCompare;

                int rawLengthCompare = rawA.Length.CompareTo(rawB.Length);
                if (rawLengthCompare != 0) return rawLengthCompare;

                continue;
            }

            int charCompare = char.ToUpperInvariant(ca).CompareTo(char.ToUpperInvariant(cb));
            if (charCompare != 0) return charCompare;

            ia++;
            ib++;
        }

        return a.Length.CompareTo(b.Length);
    }

    private static ReadOnlySpan<char> TrimLeadingZeroes(ReadOnlySpan<char> value)
    {
        int index = 0;
        while (index < value.Length - 1 && value[index] == '0') index++;
        return value[index..];
    }
}
