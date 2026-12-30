using Microsoft.AspNetCore.Mvc;

public record Customer(int Id, string Name);

[ApiController]
[Route("[customers]")]
public class CustomersController : ControllerBase
{
    [HttpGet("{id}")]
    public ActionResult<Customer> Get(int id) 
        => new Customer(id, "Ada");
}