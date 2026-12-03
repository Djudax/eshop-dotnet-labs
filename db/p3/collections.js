// Проєкт №3 — ReviewsDb (MongoDB), контекст «Відгуки та обговорення».
// Запуск: mongosh "mongodb://localhost:27017" db/p3/collections.js
// Ідемпотентно: колекції створюються, лише якщо їх немає; createIndex не дублює індекси.
db = db.getSiblingDB("ReviewsDb");

function ensureCollection(name, options) {
  if (!db.getCollectionNames().includes(name)) db.createCollection(name, options);
  else db.runCommand({ collMod: name, validator: options.validator });
}

// reviews — агрегат «Відгук»: embedded author (VO) + embedded comments[] + reference discussionId
ensureCollection("reviews", {
  validator: { $jsonSchema: {
    bsonType: "object",
    required: ["productId", "productName", "author", "rating", "text", "createdAt"],
    properties: {
      productId:   { bsonType: ["int", "long"], description: "Id товару з Каталогу (без FK)" },
      productName: { bsonType: "string", description: "денормалізовано з Каталогу, оновлюється подіями" },
      author: { bsonType: "object", required: ["userId", "displayName"],
                properties: { userId: { bsonType: "string" }, displayName: { bsonType: "string" } } },
      rating:  { bsonType: "int", minimum: 1, maximum: 5 },
      text:    { bsonType: "string", maxLength: 2000 },
      comments: { bsonType: "array", maxItems: 50 },
      version: { bsonType: "int" }
    } } }
});

// discussions — довге обговорення (reference з reviews), повідомлення — окрема колекція
ensureCollection("discussions", {
  validator: { $jsonSchema: { bsonType: "object", required: ["productId", "title", "createdAt"] } }
});

// discussionMessages — необмежено велика підколекція -> referencing на discussions
ensureCollection("discussionMessages", {
  validator: { $jsonSchema: { bsonType: "object", required: ["discussionId", "author", "text", "createdAt"] } }
});

// productRatings — гібрид: агреговані дані (денормалізовано) + topReviewIds (references)
ensureCollection("productRatings", {
  validator: { $jsonSchema: { bsonType: "object", required: ["productId", "average", "count"] } }
});

// ---- Індекси (кожен під конкретний запит) ----
db.reviews.createIndex({ productId: 1, createdAt: -1 }, { name: "ix_reviews_product_recent" });       // останні відгуки про товар
db.reviews.createIndex({ productId: 1, "author.userId": 1 }, { name: "ux_reviews_product_author", unique: true }); // 1 відгук на товар від автора
db.reviews.createIndex({ text: "text", productName: "text" }, { name: "tx_reviews_text" });           // повнотекстовий пошук
db.discussions.createIndex({ productId: 1 }, { name: "ix_discussions_product" });
db.discussionMessages.createIndex({ discussionId: 1, createdAt: 1 }, { name: "ix_messages_discussion_time" }); // стрічка повідомлень
db.productRatings.createIndex({ productId: 1 }, { name: "ux_ratings_product", unique: true });

// ---- Приклади aggregation pipeline ----
// Середній рейтинг і кількість відгуків по товарах:
// db.reviews.aggregate([{ $group: { _id: "$productId", avg: { $avg: "$rating" }, count: { $sum: 1 } } }, { $sort: { avg: -1 } }])
// Відгуки з приєднаним обговоренням (reference):
// db.reviews.aggregate([{ $match: { discussionId: { $exists: true } } },
//   { $lookup: { from: "discussions", localField: "discussionId", foreignField: "_id", as: "discussion" } }])
