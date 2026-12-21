using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ResultGen.Api.Controllers;

/// <summary>Every /api/v1 controller requires a signed-in user. Actions add permission checks on top.</summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase;
