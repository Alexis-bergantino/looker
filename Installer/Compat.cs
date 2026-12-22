// Types attendus par le compilateur pour écrire texte[5..] : absents de .NET Framework.
namespace System
{
    readonly struct Index
    {
        readonly int _value;
        public Index(int value, bool fromEnd = false) { _value = fromEnd ? ~value : value; }
        public static implicit operator Index(int value) => new(value);
        public int GetOffset(int length) => _value < 0 ? length + _value + 1 : _value;
    }

    readonly struct Range
    {
        public Index Start { get; }
        public Index End { get; }
        public Range(Index start, Index end) { Start = start; End = end; }
        public static Range StartAt(Index start) => new(start, new Index(0, true));
    }
}
