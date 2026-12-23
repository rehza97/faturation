-- Paging (ADR 0016): lists are read a page at a time in name order, so the name order is an index.
CREATE INDEX catalog_item_label_order ON catalog_item(lower(label), id);
CREATE INDEX customer_name_order ON customer(lower(display_name), id);
