namespace MojeKpir.Domain.SharedKernel.Primitives;

/// <summary>Pole/właściwość wrażliwa (rachunki, tokeny, hashe): maskowana w logach i audycie, nigdy jawna.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
public sealed class WrazliweAttribute : Attribute;
