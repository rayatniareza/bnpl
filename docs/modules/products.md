# Products

Products owns the `products` schema, catalog and versioned terms. Backoffice ProductManager prepares versions; a distinct authorized approver approves submitted terms. Use `IProductCatalogQuery` for effective terms and `IProductEligibilityService` for typed checks. Denylists override allowlists and neither makes an inactive merchant or unconfirmed member eligible. Effective windows are start-inclusive and end-exclusive.

Development reference products include individual and corporate four-installment products with 2,500 basis points upfront. Pay Later and Pay in Two start in Draft. Approved versions are immutable; changes require a new version, and overlapping approved windows are rejected. Existing credit records retain the original version reference.

Preview multiplies the integer Rial amount by basis points in widened arithmetic and rounds the upfront payment down. Divide the remainder among future installments and distribute leftover Rials from the first installment onward. For 40,000,000 IRR the four-installment preview shows 10,000,000 IRR upfront and three future payments of 10,000,000 IRR. It is not a contractual schedule or an accounting event.
