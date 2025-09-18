using Docker.DotNet;
using Docker.DotNet.Models;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace DockerWebhook.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DockerController : ControllerBase
{
    private readonly IDockerClient _dockerClient;
    private readonly ILogger<DockerController> _logger;

    public DockerController(IDockerClient dockerClient, ILogger<DockerController> logger)
    {
        _dockerClient = dockerClient;
        _logger = logger;
    }

    [HttpGet("containers")]
    [ProducesResponseType(typeof(IList<ContainerListResponse>), 200)]
    public async Task<IActionResult> GetRunningContainers()
    {
        var containers = await _dockerClient.Containers.ListContainersAsync(
            new ContainersListParameters() { All = true });
        return Ok(containers);
    }

    [HttpGet("images/{id}/inspect")]
    [ProducesResponseType(typeof(ImageInspectResponse), 200)]
    [ProducesResponseType(404)]
    public async Task<IActionResult> InspectImage(string id)
    {
        try
        {
            var image = await _dockerClient.Images.InspectImageAsync(id);
            return Ok(image);
        }
        catch (DockerImageNotFoundException ex)
        {
            _logger.LogWarning(ex, "Image with ID '{ImageID}' not found.", id);
            return NotFound($"Image with ID '{id}' not found.");
        }
    }

    [HttpPost("compose")]
    [ProducesResponseType(typeof(string), 200)]
    [ProducesResponseType(typeof(string), 400)]
    public async Task<IActionResult> DockerComposeCommand([FromQuery, DefaultValue("up -d")] string args, [FromQuery, DefaultValue(".")] string workingDir)
    {
        // Security Warning: Ensure workingDir is a trusted, validated path.
        // Exposing file system paths via API can be a security risk.
        if (!Directory.Exists(workingDir))
        {
            return BadRequest($"Working directory not found: '{workingDir}'");
        }

        var processStartInfo = new ProcessStartInfo
        {
            FileName = "docker-compose",
            Arguments = args,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetFullPath(workingDir)
        };

        using var process = new Process { StartInfo = processStartInfo };
        
        var outputBuilder = new StringBuilder();
        var errorBuilder = new StringBuilder();

        process.OutputDataReceived += (sender, e) => { if (e.Data != null) outputBuilder.AppendLine(e.Data); };
        process.ErrorDataReceived += (sender, e) => { if (e.Data != null) errorBuilder.AppendLine(e.Data); };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            _logger.LogError("Docker-compose command failed. Error: {Error}", errorBuilder.ToString());
            return BadRequest($"Docker-compose failed: {errorBuilder}");
        }

        return Ok(outputBuilder.ToString());
    }
}