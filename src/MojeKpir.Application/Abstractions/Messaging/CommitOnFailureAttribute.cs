namespace MojeKpir.Application.Abstractions.Messaging;

/// <summary>
/// Komenda, której zmiany stanu mają zostać zapisane także przy porażce (np. licznik nieudanych logowań, unieważnienie
/// sesji po ponownym użyciu refresh tokenu). Bez atrybutu porażka = rollback.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class CommitOnFailureAttribute : Attribute;
