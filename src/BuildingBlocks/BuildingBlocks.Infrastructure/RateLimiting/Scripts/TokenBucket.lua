-- KEYS[1]: bucket hash. ARGV: capacity, tokens refilled per second.
-- Returns {allowed (0 or 1), retry delay in milliseconds}.
if #KEYS ~= 1 or #ARGV ~= 2 then
    return redis.error_reply('ERR Token bucket requires one key, capacity and refill rate')
end

local capacity = tonumber(ARGV[1])
local refillRate = tonumber(ARGV[2])
if not capacity or capacity < 1 or capacity > 2147483647 or capacity % 1 ~= 0
    or not refillRate or not (refillRate > 0 and refillRate < math.huge) then
    return redis.error_reply('ERR Invalid token bucket capacity or refill rate')
end

local time = redis.call('TIME')
local nowMs = tonumber(time[1]) * 1000 + math.floor(tonumber(time[2]) / 1000)
local saved = redis.call('HMGET', KEYS[1], 'tokens', 'lastRefillMs')
local tokens = capacity
local lastRefillMs = nowMs

if saved[1] or saved[2] then
    tokens = tonumber(saved[1])
    lastRefillMs = tonumber(saved[2])
    if not tokens or not (tokens >= 0 and tokens < math.huge)
        or not lastRefillMs or lastRefillMs < 0 or lastRefillMs % 1 ~= 0 then
        return redis.error_reply('ERR Invalid token bucket state')
    end
end

local effectiveNowMs = math.max(nowMs, lastRefillMs)
local clockDelayMs = effectiveNowMs - nowMs
local elapsedMs = effectiveNowMs - lastRefillMs
tokens = math.min(capacity, tokens + (elapsedMs / 1000) * refillRate)

local allowed = 0
local retryAfterMs = 0
if tokens >= 1 then
    tokens = tokens - 1
    allowed = 1
else
    retryAfterMs = math.max(1, math.ceil(clockDelayMs + ((1 - tokens) / refillRate) * 1000))
end

local ttlMs = math.max(1, math.ceil(clockDelayMs + ((capacity - tokens) / refillRate) * 1000))
-- Match RateLimitPolicyOptions.MaxBucketDurationMilliseconds before writing state.
if ttlMs > 922337203685477 then
    return redis.error_reply('ERR Token bucket expiration exceeds the supported range')
end

redis.call('HSET', KEYS[1], 'tokens', string.format('%.17g', tokens),
    'lastRefillMs', string.format('%.0f', effectiveNowMs))
redis.call('PEXPIRE', KEYS[1], string.format('%.0f', ttlMs))
return {allowed, retryAfterMs}
