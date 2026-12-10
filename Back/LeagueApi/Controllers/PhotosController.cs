using LeagueApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace LeagueApi.Controllers;

/// <summary>Serves uploaded photos to signed-in users (the site is private, so photos are too).</summary>
[ApiController]
[Route("api/photos")]
public class PhotosController(PhotoStorage storage) : ControllerBase
{
    [HttpGet("{id:guid}")]
    [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Client)]
    public IActionResult Get(Guid id)
    {
        var found = storage.Find(id);
        if (found is null) return NotFound();
        return PhysicalFile(found.Value.Path, found.Value.ContentType);
    }
}
