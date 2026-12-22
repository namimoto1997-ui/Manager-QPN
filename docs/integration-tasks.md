# QPN Workspace integration tasks

- [x] Confirm the two applications and Windows dashboard target.
- [x] Add INT-01 through INT-05 acceptance criteria.
- [x] Add WPF dashboard as the startup window and preserve Manager as its own screen.
- [x] Start the report editor on a configured loopback port and embed its frontend with WebView2.
- [x] Package the modified report editor beside the Windows dashboard.
- [x] Verify dashboard, Manager navigation, editor launch, and shutdown on Windows.

The editor retains its own session storage and API. QPN Manager retains its SQLite database. No direct cross-database writes are introduced.
