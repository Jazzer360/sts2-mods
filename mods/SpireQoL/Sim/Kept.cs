namespace SpireQoL.Sim;

/// <summary>
/// A value worked out the first time it's asked and kept on an object the search threads share (a read model, a hand card): held in an object of its own,
/// so what is written is one reference, whole. A nullable value kept in the field itself is written in parts (that there is one, then the value), and a
/// thread reading between them takes the type's default for the answer (decision #885, SharedStartTests). Two threads asking first each work it out, the same.
/// </summary>
internal sealed record Kept<T>(T Value) where T : struct;
