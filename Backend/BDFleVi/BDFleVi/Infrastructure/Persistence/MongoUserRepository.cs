using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Domain.Users;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BDFleVi.Infrastructure.Persistence;

public sealed class MongoUserRepository : IUserRepository
{
    public const string UsersCollectionName = "users";

    private readonly IMongoCollection<UserDocument> usersCollection;

    public MongoUserRepository(IMongoDatabase database)
    {
        usersCollection = database.GetCollection<UserDocument>(UsersCollectionName);
    }

    public async Task<ApplicationUser?> GetByIdAsync(string userId, CancellationToken cancellationToken)
    {
        var document = await usersCollection
            .Find(user => user.Id == userId)
            .FirstOrDefaultAsync(cancellationToken);

        return document?.ToDomain();
    }

    public async Task<ApplicationUser?> GetByNormalizedEmailAsync(
        string normalizedEmail,
        CancellationToken cancellationToken)
    {
        var document = await usersCollection
            .Find(user => user.NormalizedEmail == normalizedEmail)
            .FirstOrDefaultAsync(cancellationToken);

        return document?.ToDomain();
    }

    public async Task AddAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        await usersCollection.InsertOneAsync(UserDocument.FromDomain(user), cancellationToken: cancellationToken);
    }

    public async Task<long> DeleteSmokeTestUsersAsync(CancellationToken cancellationToken)
    {
        var filter = Builders<UserDocument>.Filter.Regex(
            user => user.NormalizedEmail,
            new BsonRegularExpression("^SMOKE-.*@BDFLEVI\\.LOCAL$"));
        var result = await usersCollection.DeleteManyAsync(filter, cancellationToken);

        return result.DeletedCount;
    }

    private sealed class UserDocument
    {
        public string Id { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string NormalizedEmail { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        public string PasswordHash { get; set; } = string.Empty;

        public List<string> Roles { get; set; } = [];

        public DateTimeOffset CreatedAt { get; set; }

        public static UserDocument FromDomain(ApplicationUser user)
        {
            return new UserDocument
            {
                Id = user.Id,
                Email = user.Email,
                NormalizedEmail = user.NormalizedEmail,
                DisplayName = user.DisplayName,
                PasswordHash = user.PasswordHash,
                Roles = user.Roles.ToList(),
                CreatedAt = user.CreatedAt
            };
        }

        public ApplicationUser ToDomain()
        {
            return new ApplicationUser(
                Id,
                Email,
                NormalizedEmail,
                DisplayName,
                PasswordHash,
                Roles,
                CreatedAt);
        }
    }
}
