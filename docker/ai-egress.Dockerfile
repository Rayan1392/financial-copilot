# Feature 201: SSH dynamic forward (SOCKS5 on :1080) from the Iran server to the foreign host, so calls to foreign AI
# providers leave from there. Internal compose network only; the API/worker use it when AI_EGRESS_PROXY_URL is set.
FROM alpine:3.22
RUN apk add --no-cache openssh-client
COPY docker/ai-egress-entrypoint.sh /usr/local/bin/ai-egress-entrypoint.sh
RUN chmod 755 /usr/local/bin/ai-egress-entrypoint.sh
ENTRYPOINT ["/usr/local/bin/ai-egress-entrypoint.sh"]
