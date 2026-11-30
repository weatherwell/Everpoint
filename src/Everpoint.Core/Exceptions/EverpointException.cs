namespace Everpoint.Core.Exceptions;

/// <summary>Base type for all expected (domain) errors, so the UI can catch them in one place.</summary>
public class EverpointException : Exception
{
    public EverpointException(string message) : base(message) { }
    public EverpointException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Unknown note name ("H#", "X") or pitch class outside 0–11.</summary>
public class InvalidNoteException(string message) : EverpointException(message);

/// <summary>Chord extensions that cannot be combined (e.g. "7" and "maj7") or a duplicate extension.</summary>
public class IncompatibleExtensionException(string message) : EverpointException(message);

/// <summary>String or fret index outside the fretboard.</summary>
public class FretOutOfRangeException(string message) : EverpointException(message);

/// <summary>Library file is corrupted or cannot be read/written.</summary>
public class StorageException(string message, Exception inner) : EverpointException(message, inner);
