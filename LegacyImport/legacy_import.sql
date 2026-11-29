/* =====================================================================================
   LuxeThread - one-off import of the old PHP data into the new FashionStore database
   -------------------------------------------------------------------------------------
   WHAT IT DOES
     * creates one shop (vendor) for each brand found in the old products table, each with its own
       owner account (login details are in legacy_vendor_accounts.csv)
     * imports the old products and gives every size its own variant (SKU) with its own stock
     * keeps the old creation dates (old times were Malaysian time, stored here as UTC)
   WHAT IT DOES NOT NEED TO DO
     * the old database held 1 user (the admin, already created by the app's seed) and
       no orders, payments or reviews, so there is nothing else to import
   BEFORE YOU RUN IT
     1. start the app once (dotnet run) so the database and the Buyer/Vendor roles exist
     2. copy the picture files in wwwroot/uploads/products (already in the zip)
   SAFE TO RUN TWICE: shops and products that already exist are skipped.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;
-- USE [FashionStore];   -- uncomment / edit if your editor is not already connected to the FashionStore database

BEGIN TRANSACTION;

DECLARE @buyerRole  INT = (SELECT Id FROM AspNetRoles WHERE NormalizedName = N'BUYER');
DECLARE @vendorRole INT = (SELECT Id FROM AspNetRoles WHERE NormalizedName = N'VENDOR');
IF @buyerRole IS NULL OR @vendorRole IS NULL
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR('The Buyer/Vendor roles do not exist yet. Start the app once (dotnet run), then run this script again.', 16, 1);
    RETURN;
END


-- ===== Shop: Hype =====
DECLARE @uid1 INT, @vid1 INT;
IF NOT EXISTS (SELECT 1 FROM Vendors WHERE BrandName = N'Hype')
BEGIN
    INSERT INTO AspNetUsers (UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash,
                             SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                             AccessFailedCount, FullName, IsActive, CreatedAt, UpdatedAt)
    VALUES (N'hype@legacy.luxethread.local', N'HYPE@LEGACY.LUXETHREAD.LOCAL', N'hype@legacy.luxethread.local', N'HYPE@LEGACY.LUXETHREAD.LOCAL', 1, N'$2b$10$lrtFXqjpxmJygrlFsH8xCe/gdQk4hkGQ2byOORxlIWV.tyJHQB9e.',
            CONVERT(nvarchar(36), NEWID()), CONVERT(nvarchar(36), NEWID()), 0, 0, 1,
            0, N'Hype (shop owner)', 1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
    SET @uid1 = SCOPE_IDENTITY();
    INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@uid1, @buyerRole), (@uid1, @vendorRole);
    INSERT INTO Vendors (UserId, BrandName, ContactEmail, Status, CreatedAt, UpdatedAt)
    VALUES (@uid1, N'Hype', N'hype@legacy.luxethread.local', N'Active', DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
END
SET @vid1 = (SELECT Id FROM Vendors WHERE BrandName = N'Hype');

-- Black Beauty Tapped Tee
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid1 AND Name = N'Black Beauty Tapped Tee')
BEGIN
    DECLARE @p1 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid1, (SELECT Id FROM Categories WHERE CategoryCode = N'SHIRT'), N'Black Beauty Tapped Tee',
            N'Loose fit cutting
100% polyester
Embroidery, emboss and normal printing
Machine wash inside out
Wash gently with like colors
Do not tumble dry', N'/uploads/products/prod_69c60ae43a01e7.96644697.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-27 13:12:13')));
    SET @p1 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p1, N'LG1-XS', N'XS', N'Standard', 149.99, 10, 1),
        (@p1, N'LG1-S', N'S', N'Standard', 149.99, 10, 1),
        (@p1, N'LG1-M', N'M', N'Standard', 149.99, 10, 1),
        (@p1, N'LG1-L', N'L', N'Standard', 149.99, 10, 1),
        (@p1, N'LG1-XL', N'XL', N'Standard', 149.99, 10, 1);
END

-- Hype the Cotton Wreath Baggy Sweatpants Black
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid1 AND Name = N'Hype the Cotton Wreath Baggy Sweatpants Black')
BEGIN
    DECLARE @p12 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid1, (SELECT Id FROM Categories WHERE CategoryCode = N'PANTS'), N'Hype the Cotton Wreath Baggy Sweatpants Black',
            N'Crafted from premium 100% cotton, these baggy sweatpants deliver effortless comfort with a distinctly relaxed silhouette. The open leg hem and generous fit provide unrestricted movement, while functional side pockets add practical versatility. An elastic waistband with drawstring ensures a secure, customizable fit. Featuring the iconic Cotton Wreath print, these Portuguese-made pants combine heritage craftsmanship with contemporary style. Machine wash normal for easy care.', N'/uploads/products/prod_69d8311a6af792.19961884.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 07:07:06')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 07:07:06')));
    SET @p12 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p12, N'LG12-XS', N'XS', N'Standard', 399.99, 10, 1),
        (@p12, N'LG12-S', N'S', N'Standard', 399.99, 10, 1),
        (@p12, N'LG12-M', N'M', N'Standard', 399.99, 10, 1),
        (@p12, N'LG12-L', N'L', N'Standard', 399.99, 10, 1),
        (@p12, N'LG12-XL', N'XL', N'Standard', 399.99, 10, 1);
END


-- ===== Shop: Stone island =====
DECLARE @uid2 INT, @vid2 INT;
IF NOT EXISTS (SELECT 1 FROM Vendors WHERE BrandName = N'Stone island')
BEGIN
    INSERT INTO AspNetUsers (UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash,
                             SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                             AccessFailedCount, FullName, IsActive, CreatedAt, UpdatedAt)
    VALUES (N'stone-island@legacy.luxethread.local', N'STONE-ISLAND@LEGACY.LUXETHREAD.LOCAL', N'stone-island@legacy.luxethread.local', N'STONE-ISLAND@LEGACY.LUXETHREAD.LOCAL', 1, N'$2b$10$m8yFoJxoqfpqJUrdde./TuxraJGEG56rdn6Nu/apFdrLNxaCiSQBa',
            CONVERT(nvarchar(36), NEWID()), CONVERT(nvarchar(36), NEWID()), 0, 0, 1,
            0, N'Stone island (shop owner)', 1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
    SET @uid2 = SCOPE_IDENTITY();
    INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@uid2, @buyerRole), (@uid2, @vendorRole);
    INSERT INTO Vendors (UserId, BrandName, ContactEmail, Status, CreatedAt, UpdatedAt)
    VALUES (@uid2, N'Stone island', N'stone-island@legacy.luxethread.local', N'Active', DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
END
SET @vid2 = (SELECT Id FROM Vendors WHERE BrandName = N'Stone island');

-- STONE ISLAND SHORT
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid2 AND Name = N'STONE ISLAND SHORT')
BEGIN
    DECLARE @p2 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid2, (SELECT Id FROM Categories WHERE CategoryCode = N'SHIRT'), N'STONE ISLAND SHORT',
            N'Designed for effortless layering, this regular-fit jacket features a hooded neckline, full zip closure, and long sleeves. Its light-colored, minimalist look with subtle black accent detailing makes it a versatile streetwear option for casual, everyday wear. With streamlined lines and a neutral pale sage green tone, this jacket embodies a.', N'/uploads/products/prod_69c60c058a5569.05998332.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-27 13:17:59')));
    SET @p2 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p2, N'LG2-XS', N'XS', N'Standard', 399.99, 6, 1),
        (@p2, N'LG2-S', N'S', N'Standard', 399.99, 6, 1),
        (@p2, N'LG2-M', N'M', N'Standard', 399.99, 6, 1),
        (@p2, N'LG2-L', N'L', N'Standard', 399.99, 6, 1),
        (@p2, N'LG2-XL', N'XL', N'Standard', 399.99, 6, 1);
END

-- STONE ISLAND SS26 TROUSERS 26SS-46 / BLACK
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid2 AND Name = N'STONE ISLAND SS26 TROUSERS 26SS-46 / BLACK')
BEGIN
    DECLARE @p4 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid2, (SELECT Id FROM Categories WHERE CategoryCode = N'PANTS'), N'STONE ISLAND SS26 TROUSERS 26SS-46 / BLACK',
            N'Dense Nylon-TC Hand Sprayed Reflective Pants
Loose fit
Made of nylon fabric
Garment dye
Highly reflective, anti-drop finish
Zip fly
Elasticated waistband with nylon tape belt and cam lock buckle
Rectangular vertical hand pockets
White Stone Island research badge on left leg', N'/uploads/products/prod_69c612ebf0d127.47793225.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-27 13:17:31')));
    SET @p4 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p4, N'LG4-XS', N'XS', N'Standard', 499.99, 7, 1),
        (@p4, N'LG4-S', N'S', N'Standard', 499.99, 7, 1),
        (@p4, N'LG4-M', N'M', N'Standard', 499.99, 7, 1),
        (@p4, N'LG4-L', N'L', N'Standard', 499.99, 7, 1),
        (@p4, N'LG4-XL', N'XL', N'Standard', 499.99, 7, 1);
END


-- ===== Shop: Balenciaga =====
DECLARE @uid3 INT, @vid3 INT;
IF NOT EXISTS (SELECT 1 FROM Vendors WHERE BrandName = N'Balenciaga')
BEGIN
    INSERT INTO AspNetUsers (UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash,
                             SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                             AccessFailedCount, FullName, IsActive, CreatedAt, UpdatedAt)
    VALUES (N'balenciaga@legacy.luxethread.local', N'BALENCIAGA@LEGACY.LUXETHREAD.LOCAL', N'balenciaga@legacy.luxethread.local', N'BALENCIAGA@LEGACY.LUXETHREAD.LOCAL', 1, N'$2b$10$Mx/7G5UqNmzEecG3/wxVquQKprfNb9jgNJ3/VQQXRGIpy239ztvmy',
            CONVERT(nvarchar(36), NEWID()), CONVERT(nvarchar(36), NEWID()), 0, 0, 1,
            0, N'Balenciaga (shop owner)', 1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
    SET @uid3 = SCOPE_IDENTITY();
    INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@uid3, @buyerRole), (@uid3, @vendorRole);
    INSERT INTO Vendors (UserId, BrandName, ContactEmail, Status, CreatedAt, UpdatedAt)
    VALUES (@uid3, N'Balenciaga', N'balenciaga@legacy.luxethread.local', N'Active', DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
END
SET @vid3 = (SELECT Id FROM Vendors WHERE BrandName = N'Balenciaga');

-- Oversized Distressed Logo-Embroidered Printed Cotton-Jersey T-Shirt
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid3 AND Name = N'Oversized Distressed Logo-Embroidered Printed Cotton-Jersey T-Shirt')
BEGIN
    DECLARE @p3 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid3, (SELECT Id FROM Categories WHERE CategoryCode = N'SHIRT'), N'Oversized Distressed Logo-Embroidered Printed Cotton-Jersey T-Shirt',
            N'Designed for a vintage feel, Balenciaga''s T-shirt has artful fading throughout. The front features the brand name embroidered in a tiny font, while the back has a magnified version printed across the shoulders. Note the minor distressing along the hem and crewneck, adding to its loveworn vibe.', N'/uploads/products/prod_69c611630c0569.33657119.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 11:04:52')));
    SET @p3 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p3, N'LG3-XS', N'XS', N'Standard', 699.99, 8, 1),
        (@p3, N'LG3-S', N'S', N'Standard', 699.99, 8, 1),
        (@p3, N'LG3-M', N'M', N'Standard', 699.99, 8, 1),
        (@p3, N'LG3-L', N'L', N'Standard', 699.99, 8, 1),
        (@p3, N'LG3-XL', N'XL', N'Standard', 699.99, 8, 1);
END

-- Balenciaga Men Cotton twill cargo pants
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid3 AND Name = N'Balenciaga Men Cotton twill cargo pants')
BEGIN
    DECLARE @p6 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid3, (SELECT Id FROM Categories WHERE CategoryCode = N'PANTS'), N'Balenciaga Men Cotton twill cargo pants',
            N'These cotton twill pants from Balenciaga will add a contemporary edge to your edit. The style is made to a cargo silhouette with jaunty flap pockets and distressed accents.', N'/uploads/products/prod_69c6147e7250e3.85452844.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-27 13:24:14')));
    SET @p6 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p6, N'LG6-XS', N'XS', N'Standard', 899.99, 5, 1),
        (@p6, N'LG6-S', N'S', N'Standard', 899.99, 5, 1),
        (@p6, N'LG6-M', N'M', N'Standard', 899.99, 5, 1),
        (@p6, N'LG6-L', N'L', N'Standard', 899.99, 5, 1),
        (@p6, N'LG6-XL', N'XL', N'Standard', 899.99, 5, 1);
END

-- Balenciaga Embroidered stretch-cotton jersey maxi dress Women
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid3 AND Name = N'Balenciaga Embroidered stretch-cotton jersey maxi dress Women')
BEGIN
    DECLARE @p7 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid3, (SELECT Id FROM Categories WHERE CategoryCode = N'DRESS'), N'Balenciaga Embroidered stretch-cotton jersey maxi dress Women',
            N'Simple and elegant, this Balenciaga T-shirt maxi dress is crafted from stretchy cotton jersey to a figure-hugging silhouette. The flared design is finished with a double crewneck, ripped-out effect, and logo embroidery.', N'/uploads/products/prod_69c6151e110cf7.85166585.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 11:05:16')));
    SET @p7 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p7, N'LG7-XS', N'XS', N'Standard', 1298.00, 2, 1),
        (@p7, N'LG7-S', N'S', N'Standard', 1298.00, 2, 1),
        (@p7, N'LG7-M', N'M', N'Standard', 1298.00, 2, 1),
        (@p7, N'LG7-L', N'L', N'Standard', 1298.00, 2, 1),
        (@p7, N'LG7-XL', N'XL', N'Standard', 1298.00, 2, 1);
END


-- ===== Shop: STAUD =====
DECLARE @uid4 INT, @vid4 INT;
IF NOT EXISTS (SELECT 1 FROM Vendors WHERE BrandName = N'STAUD')
BEGIN
    INSERT INTO AspNetUsers (UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash,
                             SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                             AccessFailedCount, FullName, IsActive, CreatedAt, UpdatedAt)
    VALUES (N'staud@legacy.luxethread.local', N'STAUD@LEGACY.LUXETHREAD.LOCAL', N'staud@legacy.luxethread.local', N'STAUD@LEGACY.LUXETHREAD.LOCAL', 1, N'$2b$10$xQCw9FE..1xmG1boOCPg8OsZf5YCtMBibtnIrBg4ct6ykQKw62bH.',
            CONVERT(nvarchar(36), NEWID()), CONVERT(nvarchar(36), NEWID()), 0, 0, 1,
            0, N'STAUD (shop owner)', 1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
    SET @uid4 = SCOPE_IDENTITY();
    INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@uid4, @buyerRole), (@uid4, @vendorRole);
    INSERT INTO Vendors (UserId, BrandName, ContactEmail, Status, CreatedAt, UpdatedAt)
    VALUES (@uid4, N'STAUD', N'staud@legacy.luxethread.local', N'Active', DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
END
SET @vid4 = (SELECT Id FROM Vendors WHERE BrandName = N'STAUD');

-- Wells pleated cotton-blend poplin midi dress
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid4 AND Name = N'Wells pleated cotton-blend poplin midi dress')
BEGIN
    DECLARE @p8 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid4, (SELECT Id FROM Categories WHERE CategoryCode = N'DRESS'), N'Wells pleated cotton-blend poplin midi dress',
            N'STAUD''s ''Wells'' dress is the kind you''ll want to wear all summer long. Made from cotton-blend poplin, it has a paneled, corset-inspired bodice that flares out to a swishy midi hem. Wear yours with neutral accessories.', N'/uploads/products/prod_69c6162c703004.71474554.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-27 13:31:24')));
    SET @p8 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p8, N'LG8-XS', N'XS', N'Standard', 399.99, 3, 1),
        (@p8, N'LG8-S', N'S', N'Standard', 399.99, 3, 1),
        (@p8, N'LG8-M', N'M', N'Standard', 399.99, 3, 1),
        (@p8, N'LG8-L', N'L', N'Standard', 399.99, 3, 1),
        (@p8, N'LG8-XL', N'XL', N'Standard', 399.99, 3, 1);
END

-- Asymmetric ribbed wool turtleneck midi dress
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid4 AND Name = N'Asymmetric ribbed wool turtleneck midi dress')
BEGIN
    DECLARE @p10 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid4, (SELECT Id FROM Categories WHERE CategoryCode = N'DRESS'), N'Asymmetric ribbed wool turtleneck midi dress',
            N'Fabrics take on an ethereal quality in Alaïa''s expert hands. This midi dress is made from ribbed wool that''s artfully gathered through the waist and fans out to a fluttering asymmetric hem.', N'/uploads/products/prod_69d829e99665e5.78959130.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 06:36:25')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 11:04:41')));
    SET @p10 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p10, N'LG10-XS', N'XS', N'Standard', 799.99, 4, 1),
        (@p10, N'LG10-S', N'S', N'Standard', 799.99, 4, 1),
        (@p10, N'LG10-M', N'M', N'Standard', 799.99, 4, 1),
        (@p10, N'LG10-L', N'L', N'Standard', 799.99, 4, 1),
        (@p10, N'LG10-XL', N'XL', N'Standard', 799.99, 4, 1);
END


-- ===== Shop: DÔEN =====
DECLARE @uid5 INT, @vid5 INT;
IF NOT EXISTS (SELECT 1 FROM Vendors WHERE BrandName = N'DÔEN')
BEGIN
    INSERT INTO AspNetUsers (UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed, PasswordHash,
                             SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                             AccessFailedCount, FullName, IsActive, CreatedAt, UpdatedAt)
    VALUES (N'doen@legacy.luxethread.local', N'DOEN@LEGACY.LUXETHREAD.LOCAL', N'doen@legacy.luxethread.local', N'DOEN@LEGACY.LUXETHREAD.LOCAL', 1, N'$2b$10$MtBe/EHy6DwLPWarNGXaUuxc9RSiz7btKW2BWyKSZoNX9U6qvZ21i',
            CONVERT(nvarchar(36), NEWID()), CONVERT(nvarchar(36), NEWID()), 0, 0, 1,
            0, N'DÔEN (shop owner)', 1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
    SET @uid5 = SCOPE_IDENTITY();
    INSERT INTO AspNetUserRoles (UserId, RoleId) VALUES (@uid5, @buyerRole), (@uid5, @vendorRole);
    INSERT INTO Vendors (UserId, BrandName, ContactEmail, Status, CreatedAt, UpdatedAt)
    VALUES (@uid5, N'DÔEN', N'doen@legacy.luxethread.local', N'Active', DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), SYSUTCDATETIME());
END
SET @vid5 = (SELECT Id FROM Vendors WHERE BrandName = N'DÔEN');

-- Melie shirred paneled pleated organic cotton-poplin midi dress
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid5 AND Name = N'Melie shirred paneled pleated organic cotton-poplin midi dress')
BEGIN
    DECLARE @p9 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid5, (SELECT Id FROM Categories WHERE CategoryCode = N'DRESS'), N'Melie shirred paneled pleated organic cotton-poplin midi dress',
            N'Effortlessly romantic and feminine, DÔEN is renowned for its vintage-inspired designs that are easy to wear. Made from breathable organic cotton-poplin, the ''Melie'' dress has a smocked bodice with a boat neckline and a skirt that flares out into pleats. Style it with sandals for a romantic summer evening look.', N'/uploads/products/prod_69c6179c217008.37434569.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-26 10:14:19')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-03-27 13:37:32')));
    SET @p9 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p9, N'LG9-XS', N'XS', N'Standard', 599.99, 4, 1),
        (@p9, N'LG9-S', N'S', N'Standard', 599.99, 4, 1),
        (@p9, N'LG9-M', N'M', N'Standard', 599.99, 4, 1),
        (@p9, N'LG9-L', N'L', N'Standard', 599.99, 3, 1),
        (@p9, N'LG9-XL', N'XL', N'Standard', 599.99, 3, 1);
END

-- La Robe Saudade voile maxi dress
IF NOT EXISTS (SELECT 1 FROM Products WHERE VendorId = @vid5 AND Name = N'La Robe Saudade voile maxi dress')
BEGIN
    DECLARE @p11 INT;
    INSERT INTO Products (VendorId, CategoryId, Name, Description, ImagePath, IsActive, CreatedAt, UpdatedAt)
    VALUES (@vid5, (SELECT Id FROM Categories WHERE CategoryCode = N'DRESS'), N'La Robe Saudade voile maxi dress',
            N'The La Robe Saudade dress is a maxi-length take on a standout style from Jacquemus'' L''Annee 1997 runway show. This figure-skimming style in black voile has a draped neckline, strappy open back and one-sided ruching.

Material: 88% viscose, 12% polyamide
Care instructions: dry clean
Made in Romania
Color: black
Designer color name: Ivory Glow
Item color: black
Closure: zipped side
Adjustable shoulder straps', N'/uploads/products/prod_69d82fc5197e63.78370152.png',
            1, DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 07:01:25')), DATEADD(HOUR,-8,CONVERT(datetime2,'2026-04-10 07:01:25')));
    SET @p11 = SCOPE_IDENTITY();
    INSERT INTO ProductSkus (ProductId, SkuCode, Size, Color, Price, StockQuantity, IsActive)
    VALUES (@p11, N'LG11-XS', N'XS', N'Standard', 998.88, 6, 1),
        (@p11, N'LG11-S', N'S', N'Standard', 998.88, 6, 1),
        (@p11, N'LG11-M', N'M', N'Standard', 998.88, 6, 1),
        (@p11, N'LG11-L', N'L', N'Standard', 998.88, 6, 1),
        (@p11, N'LG11-XL', N'XL', N'Standard', 998.88, 6, 1);
END


UPDATE p
SET p.Price = ISNULL(s.MinPrice, 0),
    p.StockQty = ISNULL(s.TotalStock, 0)
FROM Products p
CROSS APPLY (
    SELECT MIN(Price) AS MinPrice, SUM(StockQuantity) AS TotalStock
    FROM ProductSkus
    WHERE ProductId = p.Id AND IsActive = 1
) s;

COMMIT TRANSACTION;

-- quick check
SELECT (SELECT COUNT(*) FROM Vendors)     AS Shops,
       (SELECT COUNT(*) FROM Products)    AS Products,
       (SELECT COUNT(*) FROM ProductSkus) AS Variants,
       (SELECT SUM(StockQuantity) FROM ProductSkus) AS TotalStock;
