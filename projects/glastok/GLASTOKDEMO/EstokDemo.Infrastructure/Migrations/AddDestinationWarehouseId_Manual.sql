-- Migration: AddDestinationWarehouseIdToStockMovement
-- Add DestinationWarehouseId column to StockMovements table

IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[StockMovements]') AND name = 'DestinationWarehouseId')
BEGIN
    ALTER TABLE [StockMovements]
    ADD [DestinationWarehouseId] int NULL;
    
    CREATE INDEX [IX_StockMovements_DestinationWarehouseId] 
    ON [StockMovements] ([DestinationWarehouseId]);
    
    ALTER TABLE [StockMovements]
    ADD CONSTRAINT [FK_StockMovements_Warehouses_DestinationWarehouseId] 
    FOREIGN KEY ([DestinationWarehouseId]) 
    REFERENCES [Warehouses] ([Id]) 
    ON DELETE NO ACTION;
    
    PRINT 'DestinationWarehouseId column added successfully';
END
ELSE
BEGIN
    PRINT 'DestinationWarehouseId column already exists';
END
