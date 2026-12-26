namespace Sanitizer.Core;

/// <summary>What was found. Earlier kinds win when two matches overlap.</summary>
public enum SecretKind { PrivateKey, ApiKey, Token, Password, Card, Aadhaar, Pan, Upi, Ifsc, Email, Phone, Custom }

public readonly record struct Finding(SecretKind Kind, int Start, int Length)
{
    public int End => Start + Length;
}
