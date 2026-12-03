using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson.Serialization.Serializers;
using Reviews.Domain.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.ValueObjects;

namespace Reviews.Infrastructure.Persistence;

/// <summary>
/// Мапінг доменних класів на BSON без атрибутів у Domain (persistence ignorance).
/// camelCase-імена полів, ObjectId як string, приватне поле _comments, VO через конструктори.
/// </summary>
public static class BsonMappings
{
    private static int _registered;

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1) return;     // ідемпотентно

        ConventionRegistry.Register("reviews-conventions", new ConventionPack
        {
            new CamelCaseElementNameConvention(),
            new IgnoreExtraElementsConvention(true),                    // гнучка схема: photos, pros, cons…
            new EnumRepresentationConvention(BsonType.String)
        }, _ => true);

        BsonClassMap.RegisterClassMap<BaseEntity>(cm =>
        {
            cm.AutoMap();
            cm.MapIdMember(e => e.Id)
              .SetIdGenerator(StringObjectIdGenerator.Instance)
              .SetSerializer(new StringSerializer(BsonType.ObjectId));
            cm.MapMember(e => e.CreatedAt).SetSerializer(new DateTimeSerializer(DateTimeKind.Utc));
            cm.MapMember(e => e.UpdatedAt).SetIgnoreIfNull(true);
        });

        BsonClassMap.RegisterClassMap<Review>(cm =>
        {
            cm.AutoMap();
            cm.MapMember(r => r.Rating).SetSerializer(new RatingSerializer());
            cm.UnmapMember(r => r.Comments);
            cm.MapField("_comments").SetElementName("comments");
        });

        BsonClassMap.RegisterClassMap<Author>(cm =>
        {
            cm.MapMember(a => a.UserId);
            cm.MapMember(a => a.DisplayName);
            cm.MapCreator(a => new Author(a.UserId, a.DisplayName));
        });

        BsonClassMap.RegisterClassMap<Comment>(cm =>
        {
            cm.MapMember(c => c.Author);
            cm.MapMember(c => c.Text);
            cm.MapMember(c => c.CreatedAt).SetSerializer(new DateTimeSerializer(DateTimeKind.Utc));
            cm.MapCreator(c => new Comment(c.Author, c.Text, c.CreatedAt));
        });
    }

    /// <summary>Value Object Rating зберігається як звичайний int (сумісно з db/p3/seed.js).</summary>
    private sealed class RatingSerializer : SerializerBase<Rating>
    {
        public override Rating Deserialize(BsonDeserializationContext context, BsonDeserializationArgs args)
            => new(context.Reader.CurrentBsonType == BsonType.Double ? (int)context.Reader.ReadDouble() : context.Reader.ReadInt32());

        public override void Serialize(BsonSerializationContext context, BsonSerializationArgs args, Rating value)
            => context.Writer.WriteInt32(value.Value);
    }
}
