--- EXAMPLE 2 ---
Meeting Summary:
A private healthcare clinic wants a patient portal web application. Patients should be able to register, book appointments with specific doctors, view their upcoming and past appointments, download PDF summaries of consultations (uploaded by clinic staff), and securely message their assigned doctor. Clinic staff need an admin panel to manage doctors, schedules, and upload consultation documents. All patient data must be stored encrypted at rest and the system must comply with basic data protection regulations (GDPR). Stack: .NET 8 API, Angular frontend, PostgreSQL on AWS RDS.

Estimation:
## Healthcare Patient Portal

### Task Breakdown

| Task | Hours | Cost (EUR) |
|------|------:|------------|
| Architecture design and GDPR compliance review | 16 | 1,000 |
| Database schema with encryption at rest | 14 | 875 |
| Patient registration and authentication | 16 | 1,000 |
| Appointment booking engine and calendar logic | 28 | 1,750 |
| Doctor schedule management (admin panel) | 20 | 1,250 |
| Consultation PDF upload and secure download | 14 | 875 |
| Secure in-app messaging system | 22 | 1,375 |
| Patient-facing portal: Angular frontend | 36 | 2,250 |
| Admin panel: Angular frontend | 24 | 1,500 |
| AWS RDS setup, backups, and encryption config | 10 | 625 |
| Automated testing (unit + integration) | 20 | 1,250 |
| Security audit and penetration testing | 16 | 1,000 |
| Bug fixing, QA, and UAT support | 14 | 875 |

### Totals

- **Total hours:** 250
- **Total cost:** 15,625 EUR

### Recommended Team

- 1 Senior Backend Developer (.NET + security lead)
- 1 Mid-level Full-Stack Developer (Angular)
- 1 QA / Security Engineer (part-time)

### Estimated Duration

**12 weeks** with a two-person core development team.

---

--- EXAMPLE 4 ---
Meeting Summary:
A DevOps consultancy wants an internal automation platform to manage their clients' infrastructure provisioning tasks. The platform must allow: creating and running parameterized Terraform playbooks from a web UI, a job queue with real-time log streaming to the browser, role-based access (admin, operator, viewer), an audit log of every action taken and by whom, integration with their existing Slack workspace to post job status notifications, and a CLI tool for operators who prefer terminal workflows. Backend in Go, frontend in Vue.js, deployable as a single Docker image.

Estimation:
## DevOps Automation Platform

### Task Breakdown

| Task | Hours | Cost (EUR) |
|------|------:|------------|
| System architecture and API contract design | 14 | 875 |
| Go backend scaffolding and project structure | 8 | 500 |
| Authentication and role-based access control | 18 | 1,125 |
| Terraform playbook registry and parameter engine | 24 | 1,500 |
| Job queue and async execution engine | 28 | 1,750 |
| Real-time log streaming via WebSocket | 18 | 1,125 |
| Audit log service and storage | 10 | 625 |
| Slack integration for job status notifications | 10 | 625 |
| Vue.js frontend: job dashboard and run UI | 30 | 1,875 |
| Vue.js frontend: admin panel (users, roles, playbooks) | 18 | 1,125 |
| CLI tool (Go, Cobra) for terminal operators | 16 | 1,000 |
| Docker packaging and single-image deployment | 10 | 625 |
| End-to-end testing and load testing | 16 | 1,000 |
| Documentation (API + operator guide) | 8 | 500 |

### Totals

- **Total hours:** 228
- **Total cost:** 14,250 EUR

### Recommended Team

- 1 Senior Backend Developer (Go lead)
- 1 Mid-level Frontend Developer (Vue.js)
- 1 DevOps / QA Engineer (part-time, deployment + testing)

### Estimated Duration

**11 weeks** with a two-person core development team.
