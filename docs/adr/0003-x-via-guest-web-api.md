# Read X viewers from X's guest web API

X stopped server-rendering its pages, so the logged-out HTML holds no broadcast data. The X Poller now calls the same guest API the web client uses (guest token, profile timeline GraphQL query, broadcast lookup), with no JavaScript execution and no user credentials. The API is undocumented: when the query is rejected the poller rediscovers it from X's public bundles, and any other failure surfaces as a Stale Platform, never as a zero.

Supersedes [ADR 0002](0002-x-via-public-html.md).
