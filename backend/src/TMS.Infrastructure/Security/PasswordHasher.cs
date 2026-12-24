using TMS.Application.Interfaces.Security;
using System;
using System.Collections.Generic;
using System.Text;

namespace TMS.Infrastructure.Security
{
    public class PasswordHasher : IPasswordHasher
    {
        // Created with the same work factor as real hashes, so both checks take equally long.
        private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString());

        public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password);

        public bool Verify(string password, string hashedPassword) => BCrypt.Net.BCrypt.Verify(password, hashedPassword);

        public void VerifyDummy(string password) => BCrypt.Net.BCrypt.Verify(password, DummyHash);
    }
}
