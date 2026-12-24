namespace TMS.Application.Interfaces.Security;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hashedPassword);
    /// <summary>Does the work of a real check without a user, so both cases take equally long.</summary>
    void VerifyDummy(string password);
}
