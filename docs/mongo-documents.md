# MongoDB — колекції та приклади документів (ReviewsDb)

| Колекція | Підхід | Чому |
|---|---|---|
| `reviews` | **embedding** (`author`, `comments[]`) + **reference** (`discussionId`) | коментарів мало, завжди читаються з відгуком; обговорення — окремо |
| `discussions` | корінь обговорення | слабко пов'язане з відгуком |
| `discussionMessages` | **referencing** (`discussionId`) | тисячі повідомлень — не вміщуються в документ (16 MB) |
| `productRatings` | **гібрид**: вбудовані агрегати + масив посилань `topReviewIds` | швидке читання картки товару |

## reviews (документи різної структури)
```json
{
  "_id": ObjectId("..."),
  "productId": 1,
  "productName": "Ноутбук X15",
  "author": { "userId": "u-17", "displayName": "Олена" },
  "rating": 5,
  "text": "Чудовий екран",
  "photos": ["img1.jpg", "img2.jpg"],
  "comments": [ { "author": { "userId": "u-21", "displayName": "Андрій" }, "text": "Згоден", "createdAt": ISODate("2026-09-01") } ],
  "discussionId": ObjectId("66f0c3000000000000000001"),
  "version": 0,
  "createdAt": ISODate("2026-09-01")
}
```
```json
{ "productId": 1, "productName": "Ноутбук X15", "author": { "userId": "u-21", "displayName": "Андрій" },
  "rating": 4, "text": "Трохи важкий", "comments": [], "pros": ["екран"], "cons": ["вага"], "version": 0 }
```
```json
{ "productId": 4, "productName": "Книга «Чистий код»", "author": { "userId": "u-30", "displayName": "Sean O'Brien" },
  "rating": 5, "text": "Must read", "verifiedPurchase": { "orderId": 1, "purchasedAt": ISODate("...") } }
```

## productRatings (гібрид)
```json
{ "productId": 1, "productName": "Ноутбук X15", "average": 4.5, "count": 2,
  "distribution": { "5": 1, "4": 1, "3": 0, "2": 0, "1": 0 },
  "topReviewIds": [ ObjectId("..."), ObjectId("...") ] }
```

## Запити
```js
db.reviews.find({ productId: 1 }).sort({ createdAt: -1 }).skip(0).limit(10)          // пагінація
db.reviews.find({ $text: { $search: "екран" } })                                       // text-індекс
db.reviews.aggregate([{ $group: { _id: "$productId", avg: { $avg: "$rating" }, n: { $sum: 1 } } }])
db.discussionMessages.find({ discussionId: ObjectId("66f0c3000000000000000001") }).sort({ createdAt: 1 })
```
