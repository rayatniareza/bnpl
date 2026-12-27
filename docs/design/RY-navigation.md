# RY navigation

## Customer

- The bottom navigation keeps Home, Credit, Stores, Installments and Profile reachable at every supported width. Home's compact Quick Services links only to Purchases and Notifications; About the App is in Profile.
- Before KYC approval, Home shows the server-reported status, progress and next action. Review states show a tracking action rather than an invitation to start another request. Approved Home gives credit and installments priority; the compact identity result still links to the KYC history and is labeled as a simulated review.
- Credit shows facilities before the how-to guide. Multiple facilities are stacked on narrow screens and displayed in a two-column grid when space allows. The selector can show every facility on the current page or focus on a single one. Each facility retains its own details and movement history.
- Approved Home links each eligible offer directly to its detail URL. Corporate offers include the organization, membership and program in the selection so a reload cannot silently switch the customer to a different offer. Home omits confirmed-empty purchases and installments, and shows outstanding debt only when positive. Failed reads still offer retry; they are not treated as empty.
- The credit application displays the server's maximum eligible amount, without an amount input. Draft save is separate from consent and submission. A changed draft quote must be reviewed again; returned applications retain their saved amount if still eligible. The maximum is not an approval.
- Choosing a valid document on the Documents page immediately starts its upload. Retry and replacement stay on the same page. Uploading both sides does not send the KYC application: submission is a separate action. A customer waiting for review can explicitly request follow-up on the KYC page; processing that request in Backoffice does not decide the KYC case.

## Operations Portals

- At `60rem` and wider, Merchant and Backoffice render a sticky navigation sidebar on the right, with a top-bar toggle. Expanded view shows route labels and, for Backoffice, group disclosure buttons. The compact rail exposes every permitted route by its icon, with group separators and link names available to assistive technology and through native hover titles. The toggle identifies the controlled sidebar and reports its expanded state.
- Backoffice stores only the desktop width preference in browser storage, separately from any session data. With no saved preference, it opens expanded. Closing or opening the mobile menu does not change it. Merchant retains its own in-memory desktop toggle.
- Below `60rem`, including 390px and 768px, the sidebar is replaced by a right-hand drawer from the top bar. The drawer uses full route labels and Backoffice group disclosures regardless of desktop preference; selecting a route, closing the drawer or pressing Escape dismisses it. Crossing to desktop dismisses any open drawer.
- Backoffice groups remain Management, Customers and Credit, Merchants and Organizations, Operations, Finance, and Configuration. A group appears only when it has a permitted route. Groups open or close independently; on navigation the section containing the nearest matching route opens, including linked detail pages. The sidebar, drawer and shortcuts do not grant access.

## Gateway

Checkout has a dedicated brand header and no portal navigation. Order context and the simulation notice remain visible in the checkout flow. The gateway does not invoke other apps' sidebar behavior.
