using System.Text;
using System.Xml.Linq;
using ComplianceWatch.Data;
using Google.Cloud.Kms.V1;
using Google.Protobuf;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Data
{
    /// <summary>The data protection key table, shared by every API instance.</summary>
    public partial class AppDb : IDataProtectionKeyContext
    {
        public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

        // The one implementation the scaffold allows; it also corrects the translation rows and maps the source gateway's table and the AI log's retry key.
        partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
        {
            TranslationRows.Configure(modelBuilder);
            SourceFetchRows.Configure(modelBuilder);
            ModelCallRows.Configure(modelBuilder);
            modelBuilder.Entity<DataProtectionKey>(e =>
            {
                e.ToTable("data_protection_key");
                e.Property(k => k.Id).HasColumnName("id");
                e.Property(k => k.FriendlyName).HasColumnName("friendly_name");
                e.Property(k => k.Xml).HasColumnName("xml");
            });
        }
    }
}

namespace ComplianceWatch.Platform.Auth
{
    public static class KeyRing
    {
        public static void AddKeyRing(this IServiceCollection services, Settings settings)
        {
            services.AddDataProtection().SetApplicationName("compliance-watch").PersistKeysToDbContext<AppDb>();
            if (settings.DataProtectionKmsKey.Length > 0)
            {
                services.Configure<Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions>(o =>
                    o.XmlEncryptor = new KmsXmlEncryptor(KeyManagementServiceClient.Create(), settings.DataProtectionKmsKey));
            }
        }
    }

    /// <summary>Encrypts a data protection key's XML with Cloud KMS before it is stored.</summary>
    public sealed class KmsXmlEncryptor(KeyManagementServiceClient kms, string keyName) : IXmlEncryptor
    {
        public EncryptedXmlInfo Encrypt(XElement plaintextElement)
        {
            var response = kms.Encrypt(keyName, ByteString.CopyFrom(Encoding.UTF8.GetBytes(plaintextElement.ToString(SaveOptions.DisableFormatting))));
            var element = new XElement("encryptedKey",
                new XAttribute("kmsKey", keyName),
                new XElement("value", Convert.ToBase64String(response.Ciphertext.ToByteArray())));
            return new EncryptedXmlInfo(element, typeof(KmsXmlDecryptor));
        }
    }

    /// <summary>Decrypts what <see cref="KmsXmlEncryptor"/> stored. Data protection creates it by type.</summary>
    public sealed class KmsXmlDecryptor : IXmlDecryptor
    {
        private static readonly Lazy<KeyManagementServiceClient> Kms = new(KeyManagementServiceClient.Create);

        public XElement Decrypt(XElement encryptedElement)
        {
            var keyName = (string)encryptedElement.Attribute("kmsKey")!;
            var ciphertext = Convert.FromBase64String((string)encryptedElement.Element("value")!);
            var response = Kms.Value.Decrypt(keyName, ByteString.CopyFrom(ciphertext));
            return XElement.Parse(Encoding.UTF8.GetString(response.Plaintext.ToByteArray()));
        }
    }
}
