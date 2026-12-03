using AutoMapper;
using Catalog.Bll.Dto;
using Catalog.Domain.Entities;

namespace Catalog.Bll.Mapping;

public class CatalogProfile : Profile
{
    public CatalogProfile()
    {
        CreateMap<Product, ProductDto>()
            .ForCtorParam(nameof(ProductDto.BrandName), o => o.MapFrom(p => p.Brand != null ? p.Brand.Name : null));

        CreateMap<Product, ProductDetailsDto>()
            .ForCtorParam(nameof(ProductDetailsDto.BrandName), o => o.MapFrom(p => p.Brand != null ? p.Brand.Name : null))
            .ForCtorParam(nameof(ProductDetailsDto.Description), o => o.MapFrom(p => p.Detail != null ? p.Detail.Description : null))
            .ForCtorParam(nameof(ProductDetailsDto.Manufacturer), o => o.MapFrom(p => p.Detail != null ? p.Detail.Manufacturer : null))
            .ForCtorParam(nameof(ProductDetailsDto.Images), o => o.MapFrom(p => p.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).ToList()))
            .ForCtorParam(nameof(ProductDetailsDto.Categories), o => o.MapFrom(p =>
                p.ProductCategories.Select(pc => new CategoryShortDto(pc.CategoryId, pc.Category.Name, pc.AddedAt)).ToList()));

        CreateMap<Category, CategoryDto>();
        CreateMap<Category, CategoryWithProductsDto>()
            .ForCtorParam(nameof(CategoryWithProductsDto.Products), o => o.MapFrom(c => c.ProductCategories.Select(pc => pc.Product)));
    }
}
