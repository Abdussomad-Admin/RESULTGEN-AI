namespace ResultGen.Core.Identity;

/// <summary>Claims added to the sign-in cookie by the claims principal factory.</summary>
public static class ResultGenClaimTypes
{
    public const string SchoolId = "rg:school_id";
    public const string Role = "rg:school_role";
    public const string FullName = "rg:full_name";
    public const string PlatformAdmin = "rg:platform_admin";
}
