using AiDevOpsDashboard.Models;
using AiDevOpsDashboard.Services;
using Microsoft.AspNetCore.Mvc;

namespace AiDevOpsDashboard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AskController : ControllerBase
{
    private readonly ClaudeService _ai;
    private readonly ILogger<AskController> _log;

    public AskController(ClaudeService ai, ILogger<AskController> log)
    {
        _ai = ai;
        _log = log;
    }

    [HttpPost]
    public async Task<ActionResult<AskResponse>> Post([FromBody] AskRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Prompt))
            return BadRequest(new { error = "Prompt is required." });

        try
        {
            var result = await _ai.AskAsync(req.Prompt);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ask failed");
            return StatusCode(500, new { error = ex.Message });
        }
    }
}
