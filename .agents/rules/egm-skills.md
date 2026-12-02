---
trigger: always_on
description: Always use EGM subagents and skills in tasks for planning, design, implementation, and review.
---

# Use EGM Skills & Subagents Judiciously

Before invoking any EGM subagent, **evaluate whether the task actually needs it** to avoid wasting quota on trivial or straightforward work:

- **Skip EGM subagents** for simple, well-scoped tasks (e.g., quick edits, single-file fixes, straightforward config/CI changes, or direct questions).
- **Use EGM subagents** only when the task is genuinely complex, ambiguous, architectural, or high-risk:
  - **Architecture & Simplicity**: Use `egm-design` (system architecture, scalability, risks) and `egm-zoom-out` (simplicity, YAGNI, codebase reuse) for major design decisions.
  - **Implementation Readiness**: Use `egm-implementation-readiness` to verify complex, multi-step plans before coding.
  - **Codebase & Technical Accuracy**: Use `egm-codebase-details` to audit large or cross-cutting changes against actual codebase implementation.
  - **Clarity & Structure**: Use `egm-comprehension`, `egm-structural`, and `egm-style` for major docs, ADRs, and specs.
  - **Problem Solving**: Use `egm-inventive-catalyst` when resolving complex technical contradictions.
  - **Orchestration & Synthesis**: Use `egm-synthesizer` to aggregate parallel EGM reviews and `egm-bootstrap-orchestrator` for directory README documentation.
