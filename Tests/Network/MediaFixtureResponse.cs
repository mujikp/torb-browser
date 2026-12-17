internal sealed record MediaFixtureResponse(string ContentType, byte[] Bytes, string ExtraHeaders = "", long? DeclaredLength = null);
