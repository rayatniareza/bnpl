# Development risk recommendations

Risk evaluates a typed set of facts from application-owned contracts. Facts are nullable when not known. An explicit mandatory failure is not offset by a positive result on another rule, and missing critical evidence is not a pass. A recommendation and limit are engineering outputs for manual review, not a probability of default or a final credit decision.

Policies pin rule order, parameters and effective version. Assessments retain their version, normalized input facts, evaluated outcomes and reason codes. Store opaque references rather than duplicating KYC documents, credentials, or personal identifiers. Internal evidence belongs in authorized Backoffice views; customer messages are a separate contract.

Simulation is non-binding and never writes a facility or creates exposure. The API derives authorized customer facts on the server. No external credit bureau, demographic scoring, arbitrary executable rules, or production underwriting is enabled.
