# OpenTMS & WMS — Enterprise Indian Transport & Warehouse Management System

A unified, high-performance Enterprise Resource Planning (ERP) platform for Transport Management Systems (TMS) and Warehouse Management Systems (WMS), fully compliant with Indian GST Rule 138, GTA Reverse Charge Mechanism (5% RCM), FASTag satellite telematics, and E-Way Bill integrations.

---

## 🏗️ Clean System Architecture

```text
open_tms/
├── frontend-angular/       # Angular 16 Single-Page Application (Corporate White UI)
└── backend-spring/         # Java 17 / Spring Boot 3 REST API Backend
    └── src/main/resources/ # AWS RDS PostgreSQL Database Migration Scripts (V1, V2)
```

- **Frontend UI**: **Angular 16 Single-Page Application (SPA)** (`frontend-angular/`)
  - Corporate White UI Design with Login Portal & Executive Topbar.
  - 18 Operational Page Components covering TMS & WMS pipelines.
- **Backend API**: **Java 17 / Spring Boot 3 REST API** (`backend-spring/`)
  - Spring Data JPA, Hibernate ORM, and Tomcat Embedded Server (Port 8080).
  - War/Jar dual deployment support for Microsoft IIS & Linux servers.
- **Production Database**: **AWS RDS PostgreSQL**
  - Host: `prosperdb.cp0cqi6a67nc.us-east-1.rds.amazonaws.com:5432`
  - Database: `opentms_db`

---

## 🚀 How to Run the Application

### 1. Run Java 17 / Spring Boot 3 Backend
```bash
mvn -f backend-spring/pom.xml spring-boot:run
```
- REST API Server: `http://localhost:8080/`

### 2. Run Angular 16 Frontend UI
```bash
npm --prefix frontend-angular start
```
- Web Application Portal: `http://127.0.0.1:4200/`

---

## 🔑 Demo Login Credentials
- **Warehouse Manager**: `wm@opentms.in`
- **Fleet Logistics**: `fleet@opentms.in`
- **Finance Admin**: `finance@opentms.in`
- **Password**: `password123`
