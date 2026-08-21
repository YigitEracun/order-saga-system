-- Database-per-service, but only one PostgreSQL container.
--
-- Each service still gets its own isolated database and cannot see the others'
-- tables, which is what "database per service" is really about. Running three
-- separate containers would prove the same point while using three times the
-- memory, so for a demo one instance with three databases is the better trade.
CREATE DATABASE order_db;
CREATE DATABASE inventory_db;
CREATE DATABASE payment_db;
