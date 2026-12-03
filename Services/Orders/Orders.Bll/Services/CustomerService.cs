using AutoMapper;
using Orders.Bll.Dto;
using Orders.Dal.Interfaces;
using Orders.Domain;
using Orders.Domain.Exceptions;

namespace Orders.Bll.Services;

public interface ICustomerService
{
    Task<CustomerDto> GetByIdAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<CustomerDto>> GetAllAsync(CancellationToken ct);
    Task<CustomerDto> CreateAsync(CreateCustomerDto input, CancellationToken ct);
}

public sealed class CustomerService(IUnitOfWork uow, IMapper mapper) : ICustomerService
{
    public async Task<CustomerDto> GetByIdAsync(long id, CancellationToken ct)
        => mapper.Map<CustomerDto>(await uow.Customers.GetByIdAsync(id, ct)
                                   ?? throw new NotFoundException($"Customer {id} not found"));

    public async Task<IReadOnlyList<CustomerDto>> GetAllAsync(CancellationToken ct)
        => mapper.Map<List<CustomerDto>>(await uow.Customers.GetAllAsync(ct));

    public async Task<CustomerDto> CreateAsync(CreateCustomerDto input, CancellationToken ct)
    {
        if (await uow.Customers.ExistsByEmailAsync(input.Email, ct))
            throw new BusinessConflictException($"Customer with email '{input.Email}' already exists");
        var customer = mapper.Map<Customer>(input);
        customer.Id = await uow.Customers.AddAsync(customer, ct);
        return mapper.Map<CustomerDto>(customer);
    }
}

public interface IProductService
{
    Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken ct);
    Task<ProductDto> GetByIdAsync(long id, CancellationToken ct);
}

public sealed class ProductService(IUnitOfWork uow, IMapper mapper) : IProductService
{
    public async Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken ct)
        => mapper.Map<List<ProductDto>>(await uow.Products.GetAllAsync(ct));

    public async Task<ProductDto> GetByIdAsync(long id, CancellationToken ct)
        => mapper.Map<ProductDto>(await uow.Products.GetByIdAsync(id, ct)
                                  ?? throw new NotFoundException($"Product {id} not found"));
}
