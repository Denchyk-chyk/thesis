using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BDFleVi.Controllers;

[ApiController]
[Route("health")]
public sealed class HealthController : ControllerBase
{
    private readonly IMongoDatabase database;

    public HealthController(IMongoDatabase database)
    {
        this.database = database;
    }

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        await database.RunCommandAsync((Command<BsonDocument>)"{ping:1}", cancellationToken: cancellationToken);

        return Ok(new
        {
            status = "Healthy",
            service = "BDFleVi.Api"
        });
    }
}
