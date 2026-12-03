using AutoMapper;
using Orders.Bll.Dto;
using Orders.Domain;

namespace Orders.Bll.Mapping;

/// <summary>Усі профілі AutoMapper сервісу — централізовано в BLL.</summary>
public class OrdersProfile : Profile
{
    public OrdersProfile()
    {
        CreateMap<OrderItem, OrderItemDto>();
        CreateMap<Order, OrderDto>();
        CreateMap<Customer, CustomerDto>();
        CreateMap<Product, ProductDto>();
        CreateMap<CreateCustomerDto, Customer>()
            .ForMember(d => d.Id, o => o.Ignore())
            .ForMember(d => d.CreatedAt, o => o.Ignore())
            .ForMember(d => d.IsDeleted, o => o.Ignore());
    }
}
