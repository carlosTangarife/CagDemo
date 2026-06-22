--- EXAMPLE 1 ---
Meeting Summary:
The client runs a mid-size e-commerce business and needs a custom order management system to replace their spreadsheet-based workflow. They need: order ingestion from their existing Shopify store via webhook, a backoffice dashboard to track order status (pending, processing, shipped, delivered, cancelled), automatic email notifications to customers at each status change, a supplier portal where vendors can mark items as ready for dispatch, bulk order export to CSV, and a reporting module with monthly revenue and fulfillment KPIs. The tech stack preference is .NET 8 for the backend and React for the frontend. They already have an Azure subscription.

Estimation:
## E-Commerce Order Management System

### Task Breakdown

| Task | Hours | Cost (EUR) |
|------|------:|------------|
| Requirements analysis and system design | 14 | 875 |
| Database schema and EF Core migrations | 10 | 625 |
| Shopify webhook ingestion and order sync | 18 | 1,125 |
| Order status management API | 20 | 1,250 |
| Customer email notification service | 12 | 750 |
| Supplier portal (authentication + dispatch UI) | 22 | 1,375 |
| Backoffice dashboard: order list, filters, detail view | 28 | 1,750 |
| Bulk CSV export module | 8 | 500 |
| Reporting module: revenue and fulfillment KPIs | 18 | 1,125 |
| Azure deployment and infrastructure setup | 12 | 750 |
| Integration testing and QA | 18 | 1,125 |
| Bug fixing and stakeholder review | 10 | 625 |

### Totals

- **Total hours:** 190
- **Total cost:** 11,875 EUR

### Recommended Team

- 1 Senior Backend Developer (.NET lead)
- 1 Mid-level Full-Stack Developer (React + API integration)
- 1 QA Engineer (part-time, final 3 weeks)

### Estimated Duration

**9-10 weeks** with a two-person core team.

---

--- EXAMPLE 2 ---
Meeting Summary:
A logistics startup needs a native mobile app for their field delivery drivers. The app must support: login with company credentials, viewing assigned deliveries for the day with route order, marking deliveries as completed or failed with a photo capture as proof, offline mode for areas with poor connectivity (sync when back online), real-time GPS tracking that pushes location to a backend every 30 seconds, and push notifications for new delivery assignments. The backend API is already partially built in Node.js; we need to build only the mobile client and fill in missing API endpoints. Target platforms: iOS and Android.

Estimation:
## Field Delivery Driver Mobile App

### Task Breakdown

| Task | Hours | Cost (EUR) |
|------|------:|------------|
| UX wireframes and screen flow design | 12 | 750 |
| Project setup: React Native + CI configuration | 8 | 500 |
| Authentication and session management | 10 | 625 |
| Delivery list and detail screens | 20 | 1,250 |
| Photo capture and proof-of-delivery flow | 14 | 875 |
| Offline storage and background sync engine | 28 | 1,750 |
| Real-time GPS tracking module | 16 | 1,000 |
| Push notification integration (FCM + APNs) | 12 | 750 |
| Missing backend API endpoints (Node.js) | 18 | 1,125 |
| iOS and Android build, signing, and store prep | 10 | 625 |
| End-to-end testing on real devices | 14 | 875 |
| Bug fixing and performance profiling | 8 | 500 |

### Totals

- **Total hours:** 170
- **Total cost:** 10,625 EUR

### Recommended Team

- 1 Senior Mobile Developer (React Native lead)
- 1 Mid-level Backend Developer (Node.js API gaps)
- 1 QA Engineer (part-time, device testing)

### Estimated Duration

**8 weeks** with a two-person core development team.
