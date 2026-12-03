// Проєкт №3 — ідемпотентний seed ReviewsDb (upsert за природним ключем).
// Запуск: mongosh "mongodb://localhost:27017" db/p3/seed.js
db = db.getSiblingDB("ReviewsDb");
const now = new Date();

// discussions (reference-ціль)
db.discussions.updateOne(
  { _id: ObjectId("66f0c3000000000000000001") },
  { $setOnInsert: { productId: 1, title: "Чи підходить X15 для ігор?", createdAt: now } },
  { upsert: true });

db.discussionMessages.updateOne(
  { _id: ObjectId("66f0c4000000000000000001") },
  { $setOnInsert: { discussionId: ObjectId("66f0c3000000000000000001"),
                    author: { userId: "u-21", displayName: "Андрій" }, text: "Для легких ігор — так", createdAt: now } },
  { upsert: true });

// reviews — документи РІЗНОЇ структури в одній колекції (гнучка схема)
db.reviews.updateOne({ productId: 1, "author.userId": "u-17" }, { $setOnInsert: {
  productName: "Ноутбук X15",                                  // денормалізовано (політика дублювання)
  author: { userId: "u-17", displayName: "Олена" },             // embedded VO
  rating: NumberInt(5), text: "Чудовий екран",
  photos: ["img1.jpg", "img2.jpg"],                             // поле лише в частини документів
  comments: [ { author: { userId: "u-21", displayName: "Андрій" }, text: "Згоден", createdAt: now } ], // embedded масив
  discussionId: ObjectId("66f0c3000000000000000001"),           // reference
  version: NumberInt(0), createdAt: now } }, { upsert: true });

db.reviews.updateOne({ productId: 1, "author.userId": "u-21" }, { $setOnInsert: {
  productName: "Ноутбук X15", author: { userId: "u-21", displayName: "Андрій" },
  rating: NumberInt(4), text: "Трохи важкий", comments: [],
  pros: ["екран", "батарея"], cons: ["вага"],                   // інший набір полів
  version: NumberInt(0), createdAt: now } }, { upsert: true });

db.reviews.updateOne({ productId: 4, "author.userId": "u-30" }, { $setOnInsert: {
  productName: "Книга «Чистий код»", author: { userId: "u-30", displayName: "Sean O'Brien" },
  rating: NumberInt(5), text: "Must read", comments: [],
  verifiedPurchase: { orderId: 1, purchasedAt: now },          // ще інша структура
  version: NumberInt(0), createdAt: now } }, { upsert: true });

// productRatings — гібрид: обчислені агрегати (embedded) + topReviewIds (references)
db.productRatings.updateOne({ productId: 1 }, { $set: {
  productName: "Ноутбук X15", average: 4.5, count: NumberInt(2),
  distribution: { "5": 1, "4": 1, "3": 0, "2": 0, "1": 0 },
  topReviewIds: db.reviews.find({ productId: 1 }, { _id: 1 }).toArray().map(d => d._id),
  updatedAt: now } }, { upsert: true });

print("reviews: " + db.reviews.countDocuments());
