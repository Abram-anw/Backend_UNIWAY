
using Microsoft.AspNetCore.Mvc;

namespace UniWay.WebApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TestController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new
        {
            message = "UniWay API is working!",
            status = "Success"
        });
    }
}
