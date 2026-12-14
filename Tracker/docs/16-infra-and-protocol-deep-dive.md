# 16 · 通用基础设施与协议原理深潜

> **适用范围**：这一篇**完全不依赖任何语言、框架或本项目**。讲的是真实企业里几乎每个后端都会碰到、但很少在业务代码里看见的那一层：网络协议、网关、Redis、消息队列、搜索/对象存储、操作系统与容器。
>
> **为什么必须懂**：这一层的组件通常不由你开发，但**参数由你配、故障由你背**。配错不报错，只是「偶发慢」「偶尔 502」「发布时抖一下」。前端转全栈最大的知识断层就在这里——过去这些由浏览器和运维兜着，现在要自己判断。
>
> **固定读法**：每条按 `解决什么 → 机制原理 → 关键参数 / 取舍 → 真实故障 → 怎么验证` 五段。「怎么验证re」给的是可执行的观测点或命令，把原理变成可证伪的判断。
>
> 配套：[15](15-backend-complete-map.md) 是全集目录，[17](17-engineering-fundamentals.md) 补工程基础与数据原理，[14](14-enterprise-tech-deep-dive.md) 讲架构侧机制。

## §1 网络与传输：请求进来之前发生了什么

### 1.1 TCP 三次握手 / 四次挥手 / TIME_WAIT

**解决什么**：在不可靠的 IP 之上建立"可靠、有序、双向"的字节流。

**机制原理**：双方各自维护序列号（ISN 随机，防旧连接包混入）。三次握手本质是**双方各自确认"我能发、对方能收"**：`SYN` → `SYN+ACK` → `ACK`。四次挥手之所以是四次，是因为 TCP 全双工：一方 `FIN` 只关闭自己的发送方向，另一方可能还有数据要发，所以 `ACK` 与 `FIN` 分开。主动关闭方最后进入 `TIME_WAIT` 等 **2MSL**，目的是让网络中残留的旧包消散、并让被动方能收到最后的 `ACK`。

**关键参数 / 取舍**：`tcp_tw_reuse`、`tcp_fin_timeout`、半连接队列 `somaxconn` / `tcp_max_syn_backlog`、端口范围 `ip_local_port_range`。**不要盲目关 TIME_WAIT**——它是正确性的一部分；短连接高并发应改为连接池/长连接，而不是调内核参数硬扛。

**真实故障**：
- 大量 `CLOSE_WAIT`：**应用没调用 close**（连接泄漏、没释放 DbContext/HttpClient），不是内核问题。
- 大量 `TIME_WAIT` 且端口耗尽：服务作为客户端频繁短连接调用下游，`(源IP,源端口,目的IP,目的端口)` 四元组用尽，表现为偶发 `Cannot assign requested address`。
- `SYN` 丢包 / 握手超时：半连接队列满或网络丢包，表现为首字节时间（TTFB）偶发几秒。

**怎么验证**：`ss -antp | awk '{print $1}' | sort | uniq -c` 看状态分布；`ss -s` 看汇总；`netstat -s | grep -i "listen\|overflow"` 看队列溢出；抓包 `tcpdump -i any -nn 'tcp[tcpflags] & tcp-syn != 0'` 看握手 RTT。

### 1.2 滑动窗口 / 拥塞控制 / 粘包

**解决什么**：既不压垮网络与接收方，又不浪费带宽；并解释"为什么 TCP 需要应用层自己定帧"。

**机制原理**：接收方用**接收窗口**通告剩余缓冲，发送方另有**拥塞窗口**（慢启动指数增长 → 拥塞避免线性增长 → 丢包后骤降）。真正的发送上限取两者较小值。**TCP 是字节流，没有消息边界**：三次 `send()` 可能被对端一次 `recv()` 读到，也可能一个大包被拆成多次——这就是"粘包/拆包"。自研 TCP 协议必须约定帧格式：定长、分隔符，或**长度前缀**（最常用）。

**关键参数 / 取舍**：初始拥塞窗口（IW10）、`tcp_rmem/wmem`、拥塞算法 CUBIC（默认，公平）vs BBR（按带宽时延积建模，高丢包链路更优）。`TCP_NODELAY` 关闭 Nagle 可降低小包延迟，但会增加小包数量——**交互式/实时**用，**批量传输**不用。

**真实故障**：小请求延迟莫名 40ms（Nagle + 延迟 ACK 相互作用）；跨机房大文件传输慢（拥塞窗口被丢包压住）；自研协议偶发解析失败（没处理拆包，按"一次 recv 就是一帧"写）。

**怎么验证**：`ss -ti` 看 `cwnd`、`rtt`、`delivery_rate`；`tcpdump` 看包间隔与 `PUSH` 标志；压测时对比 `TCP_NODELAY` 开关的 P99。

### 1.3 TLS 握手、证书链与 mTLS

**解决什么**：加密（防窃听）+ 身份认证（防冒充）+ 完整性（防篡改）。

**机制原理**：**非对称加密只用于协商，对称加密用于传数据**——因为非对称慢几个数量级。客户端验证服务器证书链（叶证书 → 中间 CA → 根 CA，逐级验签 + 检查域名/有效期/吊销），再用服务端公钥（或 ECDHE 临时密钥）协商出会话密钥。TLS 1.3 把往返从 2-RTT 压到 1-RTT，并支持 **0-RTT**（但 0-RTT 数据可被重放，只能用于幂等请求）。**ECDHE 提供前向保密**：即使长期私钥泄露，历史会话也解不开。mTLS 是双向验证——服务端也要求客户端出示证书，服务间调用常用。

**关键参数 / 取舍**：TLS 1.2 vs 1.3、密码套件（禁用 RC4/3DES/CBC 弱套件）、证书有效期（现普遍 90 天，必须自动化轮换）、OCSP stapling、会话复用 / session ticket。

**真实故障**：**证书过期导致全站不可访问**（最常见的"零改动全站挂"）；链不全（只部署叶证书）时部分客户端能连、部分报 `unable to get local issuer certificate`；SNI 配错导致多域名站点返回错证书；时钟不同步导致"证书尚未生效"。

**怎么验证**：`openssl s_client -connect host:443 -servername host -showcerts` 看链与有效期；`curl -vIv https://...` 看握手；`echo | openssl s_client ... 2>/dev/null | openssl x509 -noout -dates` 查到期；监控里把"证书剩余天数"做成告警。

### 1.4 DNS、CDN 与回源

**解决什么**：名字到地址、静态资源就近、源站抗压。

**机制原理**：DNS 是**分级缓存的分布式数据库**：本地缓存 → 递归解析器 → 根 → 顶级域 → 权威。`TTL` 决定记录在各级缓存的存活时间，因此**改解析不是立即生效**。CDN 把内容缓存在边缘节点，按**缓存键**（通常 `scheme + host + path + 选定 query`）命中；未命中或过期才**回源**。动态内容不缓存，但 CDN 仍可提供 TLS 终结、WAF、DDoS 吸收。

**关键参数 / 取舍**：TTL（短=切换快但查询量/依赖大）、缓存键是否忽略无关 query（忽略可提命中率但可能串数据）、`Cache-Control` / `s-maxage` / `stale-while-revalidate`、刷新（purge）与预热、回源超时与熔断。

**真实故障**：切 IP 后部分用户仍打旧机器（TTL 未过期，运营商 DNS 不守 TTL）；缓存键没带 `Accept-Language` / 设备头导致**把 A 用户的页面发给 B 用户**；上线后静态资源不更新（强缓存 + 文件名没带内容哈希）；清空缓存瞬间回源洪峰打垮源站（无预热、无 `stale-while-revalidate`）。

**怎么验证**：`dig +trace host`、`dig host @8.8.8.8` 对比各级结果；`curl -I` 看 `Age`、`X-Cache`、`Cache-Control`；用带不同头的相同 URL 验证缓存键是否隔离。

### 1.5 HTTP/1.1 → HTTP/2 → HTTP/3，以及队头阻塞

**解决什么**：一个连接上并发多路请求，减少延迟与连接数。

**机制原理**：HTTP/1.1 的 keep-alive 只是**复用连接但仍串行**，前面的响应没回来后面就得排队（**应用层队头阻塞**）；浏览器靠开 6 个连接缓解。HTTP/2 引入**二进制分帧 + stream id**，多个请求/响应帧在同一连接上交错，真正多路复用；HPACK 压缩头（静态/动态表）。但 HTTP/2 仍跑在 TCP 上，**一个丢包会让整个 TCP 连接的所有 stream 一起等重传**（传输层队头阻塞）。HTTP/3 把传输换成 **QUIC（基于 UDP 自实现可靠、拥塞控制、TLS1.3 内建）**，流之间独立重传，且支持连接迁移（网络切换不断连）。

**关键参数 / 取舍**：`h2` 单连接 vs 多连接、最大并发 stream 数、HPACK 表大小、HTTP/3 的 0-RTT 重放风险、CDN/网关是否支持 h3。**内部服务间 gRPC 依赖 HTTP/2**，浏览器直连 gRPC 需要 gRPC-Web 代理。

**真实故障**：一个大响应把同连接的小响应堵住（h2 帧优先级/流量控制配置不当）；弱网移动环境下切换网络断连（TCP 四元组变了，h2 无连接迁移）；负载均衡只支持 h2 到网关、网关到后端降级成 1.1，多路复用收益在网关后消失。

**怎么验证**：浏览器 DevTools 的 Protocol 列 / `curl --http2 -v` / `nghttp -nv`；`curl --http3`（若编译支持）；抓包看 `SETTINGS` 帧与 stream id 交错。

### 1.6 负载均衡、反向代理与 API 网关

**解决什么**：分摊流量、统一入口、把横切能力从业务里剥离。

**机制原理**：**四层**（LVS / IPVS / 云 NLB）只看 IP+端口转发，性能高但不懂 HTTP；**七层**（Nginx / 云 ALB / 网关）解析 HTTP 后按路径、头、Cookie 路由，并可做 TLS 终结、限流、鉴权、改写、灰度。算法：轮询、加权轮询、**最少连接**（长耗时场景更均衡）、**一致性哈希**（保会话/保缓存局部性）、`ip_hash`。健康检查把不健康实例摘出，但**检查间隔与失败阈值决定摘除速度**。

**关键参数 / 取舍**：`proxy_connect_timeout` / `proxy_read_timeout`（必须**自上而下递减**，否则下游等 60s、上游 30s 就超时，下游还在算）、`keepalive` 到上游的连接池、`max_fails`/`fail_timeout`、网关是否做业务编排（**不该**）、网关自身扩容与配置热加载。

**真实故障**：`502 Bad Gateway`（上游主动断连/进程重启）vs `504 Gateway Timeout`（上游超时）——**定位方向完全不同**；负载不均（用轮询但请求耗时差异大，应改最少连接）；灰度头在网关被剥掉导致灰度失效；网关没配到上游的 keepalive，高并发下端口耗尽。

**怎么验证**：`curl -v` 看 `Via`/`X-Forwarded-*` 与耗时；网关 access log 的 `upstream_time` vs `request_time`（两者差值就是排队/网络）；`nginx -T` 核对生效配置；压测时看各实例 QPS 是否均衡。

---

## §2 Redis：不只是 `get/set`

### 2.1 单线程 + IO 多路复用

**解决什么**：为什么 Redis 单线程还能到十万级 QPS，以及为什么一条慢命令会拖死整实例。

**机制原理**：Redis 的**命令执行是单线程**（6.0 后网络 IO 可多线程，但命令仍串行），配合 epoll 多路复用处理海量连接。好处是**无锁、无竞态、原子操作天然成立**（`INCR`、`Lua`、事务）；代价是**任何一个 O(N) 慢命令都会阻塞后面所有命令**。数据结构内存布局经过精细优化：小集合用 `ziplist/listpack` 紧凑编码，元素超阈值才转 `hashtable`/`skiplist`。

**关键参数 / 取舍**：`hash-max-listpack-entries/value`、`zset-max-listpack-entries`、`io-threads`。**禁止生产使用** `KEYS *`、`SMEMBERS` 大集合、`HGETALL` 大 hash；用 `SCAN` 系列游标分批。

**真实故障**：一次 `KEYS *` 让所有业务请求超时；**大 key**（几 MB 的 list/hash）删除时阻塞数百毫秒，且 cluster 迁移卡住；**热 key** 全打在单个分片上，该分片 CPU 100% 而其他分片空闲。

**怎么验证**：`SLOWLOG GET`、`INFO commandstats`、`--bigkeys` / `--hotkeys`（`redis-cli --bigkeys` 采样）、`INFO CPU`；`LATENCY DOCTOR` 看延迟尖刺。

### 2.2 过期删除、内存淘汰与三大缓存故障

**解决什么**：内存有上限时，谁被清掉；以及穿透/击穿/雪崩的机制差别。

**机制原理**：过期键靠**惰性删除**（访问时发现过期才删）+ **定期抽样删除**（后台随机抽查）结合，不是精确到期即删。内存达 `maxmemory` 后按**淘汰策略**选键：
- `noeviction`（默认，写命令直接报错）
- `allkeys-lru` / `allkeys-lfu` / `allkeys-random`（全体候选）
- `volatile-lru` / `volatile-lfu` / `volatile-ttl` / `volatile-random`（**只从设了 TTL 的键里选**，若没设过 TTL 则退化成 `noeviction`）

LRU/LFU 是**采样近似**（`maxmemory-samples` 默认 5），不是精确全局排序。

三种故障的**机制区别**：
- **穿透**：查一个库里和缓存里都不存在的 key → 每次都回源。方案：缓存空对象（短 TTL）或布隆过滤器前置拦截。
- **击穿**：**单个热 key 过期**瞬间，大量请求同时回源重建。方案：互斥锁/单飞（只放一个去重建）、逻辑过期 + 后台异步刷新、热 key 不过期。
- **雪崩**：**大批 key 同时过期**或实例整体不可用。方案：TTL 加随机抖动、多级缓存、高可用 + 限流降级。

**关键参数 / 取舍**：`maxmemory`（一般设物理内存 70~80%，留余量给 fork 与碎片）、`maxmemory-policy`、`maxmemory-samples`、空对象 TTL、布隆误判率与内存。

**真实故障**：设了 `volatile-lru` 但所有 key 都没设 TTL → 内存满后写入全报错；批量导入数据时用同一 TTL → 到点集体过期，数据库瞬时被打满；把布隆过滤器当"精确判存在"用（**它只会误判"可能存在"，不会误判"一定不存在"**，方向不能反）。

**怎么验证**：`INFO stats` 看 `keyspace_hits/misses` 算命中率、`expired_keys`、`evicted_keys`；`CONFIG GET maxmemory*`；压测时观察 `used_memory` 与命中率曲线；构造一个不存在的 key 高频请求看 DB QPS 是否抬升。

### 2.3 持久化与高可用

**解决什么**：重启不丢数据、宕机自动切换。

**机制原理**：**RDB** 是某一时刻的内存快照，`bgsave` fork 子进程写（copy-on-write，fork 瞬间内存可能翻倍）；**AOF** 追加每条写命令，重放恢复，靠 `appendfsync` 决定刷盘策略：`always`（最稳最慢）、`everysec`（默认，最多丢 1 秒）、`no`（交给 OS）。AOF 会**重写**（按当前数据生成最小命令集）防止无限膨胀。混合持久化 = RDB 全量 + 后续 AOF 增量。

高可用三条路：**主从复制**（异步，故障切换可能丢少量写）→ **哨兵**（监控 + 自动选主，但仍是单主，扩容靠客户端分片）→ **Cluster**（16384 个哈希槽分散到多主，`CRC16(key) mod 16384`，客户端可重定向 `MOVED/ASK`）。Cluster 下**多 key 操作必须同槽**（用 hash tag `{...}`），否则 `CROSSSLOT`。

**关键参数 / 取舍**：`save` 规则、`appendfsync`、`cluster-require-full-coverage`、哨兵 `quorum`、`min-replicas-to-write` / `min-replicas-max-lag`（**防脑裂**：主库如果连不上足够从库就拒绝写，避免网络分区后旧主继续接收写导致数据丢失）。

**真实故障**：**脑裂**——网络分区时哨兵把从库提为新主，旧主仍在接收写，分区恢复后旧主被降为从库、**那段时间写的全部丢失**；RDB fork 时内存不足触发 OOM；AOF 重写与 `bgsave` 同时进行导致磁盘 IO 打满；Cluster 扩容槽迁移中 `ASK` 处理不当报错。

**怎么验证**：`INFO replication` 看 `master_link_status`、`master_repl_offset` 与从库 offset 差（复制延迟）；`INFO persistence` 看 `rdb_last_bgsave_status`、`aof_last_bgrewrite_status`；`CLUSTER SLOTS` / `CLUSTER INFO`；定期做**真实恢复演练**（备份存在 ≠ 能恢复）。

### 2.4 事务、Lua、pipeline 与分布式锁

**解决什么**：多个命令的原子性、减少往返、跨进程互斥。

**机制原理**：`MULTI/EXEC` 只是**把命令排队串行执行**，**没有回滚**（中间命令失败不会撤销已执行的）——这跟数据库事务语义不同，别混淆。**Lua 脚本**整体原子执行，适合"读-判断-写"复合逻辑。`pipeline` 只是**批量发送减少 RTT**，不保证原子性（中间可能穿插其他客户端命令）。分布式锁的正确姿势：`SET key value NX PX ttl`，`value` 必须是**全局唯一随机值**，释放时用 Lua **先比对 value 再 DEL**（否则 A 的锁过期后，B 拿到锁，A 醒来把 B 的锁删了）；配套**看门狗**续期防止业务没做完锁就过期。

**关键参数 / 取舍**：锁 TTL 要大于业务最坏耗时（或续期）、Redlock 多实例方案有争议（时钟跳跃、GC 停顿），**优先用"队列串行化 / 数据库唯一约束 / 乐观并发"替代分布式锁**，锁是最后手段。

**真实故障**：`DEL` 没校验 value 导致误释放别人的锁；业务 GC 停顿超过 TTL，锁已过期被他人获取；`WATCH` 乐观锁在高争用下大量失败重试；pipeline 里塞了几万条命令阻塞其他客户端。

**怎么验证**：`INFO stats` 的 `total_net_input_bytes`、慢日志；并发测试下用唯一 value 验证释放归属；`TTL key` 观察锁过期；`redis-cli --latency` 看基线延迟。

---

## §3 消息队列：语义、分区与积压

### 3.1 三种投递语义与幂等

**解决什么**：网络不可靠时，消息到底会到几次。

**机制原理**：
- **at-most-once**：发/收后不确认，可能丢，绝不重复。
- **at-least-once**：确认失败就重投，**可能重复**（Kafka/RabbitMQ 默认路径）。
- **exactly-once**：严格意义上**跨系统无法通用保证**，工程上说的是 **effectively-once = at-least-once + 消费端幂等**，或 Kafka 事务（仅限"读 Kafka → 处理 → 写 Kafka"闭环，写外部数据库不在范围内）。

所以**消费端幂等是必做项**：去重表/唯一索引记录已处理的 `messageId` 或业务键，且**去重与业务写放在同一数据库事务**里，否则"业务成功、去重记录失败"仍会重复。

**关键参数 / 取舍**：重试次数与间隔、死信阈值、去重记录保留期（要大于最大重投窗口）。

**真实故障**：`manual ack` 改成自动 ack，消费者崩了消息已确认 → **永久丢失**；去重表用非事务的"先查再插"，并发下两条同时通过 → 重复扣款；消息里没带唯一 ID，无法幂等。

**怎么验证**：主动注入重复消息（把同一条投两次）看业务结果是否只有一份；kill 消费者进程观察未 ack 消息是否重回队列；查去重表记录与业务记录条数是否一致。

### 3.2 Kafka：分区、副本、位移与再均衡

**解决什么**：高吞吐、可回放、水平扩展。

**机制原理**：topic 分**多个 partition**，每个 partition 是**追加写的有序日志**（顺序 IO 所以快）；**分区内有序，分区间无序**。消费者以**消费组**为单位，一个分区同一时刻只被组内一个消费者消费（所以**消费者数 > 分区数没用**）。位移（offset）由消费者**提交**，`enable.auto.commit=false` + **处理完再提交**才不丢；反过来"先提交后处理"会丢。副本有 leader 与 follower，**ISR** 是"跟得上"的副本集合；`acks=all` + `min.insync.replicas` 决定写入持久性。组成员变化、分区数变化、订阅变化触发**再均衡（rebalance）**，期间整个组短暂停消费。日志清理有两种：按时间/大小删除，或 **compaction**（同 key 只保留最新值，适合状态快照）。

**关键参数 / 取舍**：分区数（决定并行上限，**只能增不能减**）、`acks`、`min.insync.replicas`、`auto.offset.reset`（`earliest`/`latest`，配错会**跳过历史或重复消费全量**）、`max.poll.records`、`session.timeout.ms`、消费 key 的选择（要有序就按同一业务键做 key）。

**真实故障**：**消费滞后（lag）持续增长** = 生产快于消费，扩容消费者无效（分区已占满），要先加分区或优化单条处理；**静默再均衡风暴**（处理太慢超过 `max.poll.interval.ms` 被踢出组，反复加入）；`auto.offset.reset=latest` 让新组上线丢掉存量数据；改了消息 key 导致相关消息落到不同分区，**顺序性被破坏**。

**怎么验证**：`kafka-consumer-groups --describe --group X` 看每个分区 `CURRENT-OFFSET` / `LOG-END-OFFSET` / `LAG`（**最核心的监控指标**）；`kafka-topics --describe` 看分区与 ISR；把 lag 做成告警而不是等用户投诉。

### 3.3 RabbitMQ、顺序、背压与 Outbox

**解决什么**：灵活路由、可靠投递、库与消息一致。

**机制原理**：RabbitMQ 是 **exchange → binding → queue** 模型（direct/topic/fanout/headers），消息推给消费者，靠 **ack** 确认；失败可 `nack` + requeue 或进**死信交换机（DLX）**。与 Kafka 的"拉 + 位移"不同，它是"推 + 预取"，`prefetch count` 控制未 ack 上限。**全局有序与吞吐互斥**：要保证全局有序只能单分区/单消费者，通常做法是"同一业务键有序"（同 key 进同队列/分区）。**背压**：有界队列 + 明确的拒绝策略优于无限堆积（无限堆积最终 OOM 且恢复时间不可控）。

**Outbox / 事务消息**解决的是经典难题："数据库写成功、消息没发出去"或反之。做法：**把要发的消息作为业务表同一事务里的一行写入 outbox 表**，再由独立进程轮询/通过 **CDC（binlog 订阅）** 投递并标记已发。这样库与消息**最终一致**，且不需要 2PC。

**关键参数 / 取舍**：`prefetch`、ack 模式、DLX 与重试次数上限（毒丸消息必须隔离，否则一条坏消息堵整队）、幂等 + 去重窗口、outbox 表清理策略。

**真实故障**：消费者异常后无限 requeue，一条坏消息把队列堵死且日志刷屏；`prefetch=0`（无限）导致单个消费者拉走全部消息、内存爆；直接"先写库再发消息"中间进程崩 → 下游永远不知道；用 2PC 跨服务导致长事务锁资源。

**怎么验证**：管理界面/`rabbitmqctl list_queues name messages_ready messages_unacknowledged`；故意投一条格式错的消息看是否进 DLX 且其他消息继续被消费；停掉消费者观察就绪数增长但不丢；对账 outbox 未投递行数与下游接收数。

---

## §4 搜索、对象存储与文件

### 4.1 倒排索引、分片与近实时

**解决什么**：关键词检索、模糊匹配，而不是数据库 `LIKE '%x%'` 全表扫。

**机制原理**：**倒排索引**把"文档 → 词"反过来存成"词 → 文档列表"，检索时求交/并集。写入时先分词（analyzer：字符过滤 → 分词器 → 词元过滤），再建索引。ES/Lucene 的**近实时（NRT）** 来自：写入先进内存 buffer + translog，**refresh**（默认 1s）生成可搜索的 segment，所以**写入后不是立刻可查**；segment 不可变，后台合并（merge）减少数量；translog 保证 `refresh` 前宕机可重放。索引分**主分片 + 副本分片**，分片数**建索引时定，改要 reindex**；文档按 `_routing`（默认 id 哈希）落到分片。

**关键参数 / 取舍**：分片大小（通常 10~50GB，`routing` 避免超大分片）、`refresh_interval`（调大提写入吞吐但降低实时性）、副本数、分词器（中文需 IK 等，别用默认 standard 按字切）、`translog.durability`。

**真实故障**：**深分页 `from+size` 越翻越慢**（每个分片都要取 `from+size` 条再聚合，改 `search_after`/scroll）；分片过多导致集群元数据压力与恢复慢；写入后立刻查不到（refresh 未发生）；把 ES 当主存储用（它不保证事务与强一致）。

**怎么验证**：`_cat/shards?v`、`_cat/indices?v` 看分片与文档数、`_cluster/health`；`_refresh` 后验证可见性；`profile` API 看查询各阶段耗时；监控 `refresh` / `merge` 时间与 `translog` 大小。

### 4.2 对象存储、CDN 与文件上传

**解决什么**：海量非结构化数据、大文件上传体验。

**机制原理**：对象存储（S3/OSS/MinIO）是 **bucket + key + 元数据** 的扁平命名空间，不是文件系统目录；按前缀做逻辑分组。上传通常走**服务端签发临时凭证/预签名 URL**，让客户端**直传对象存储**，避免文件流经应用服务器（否则带宽和连接池都被吃掉）。大文件用**分片上传**（multipart：初始化 → 逐片上传 → 合并），支持断点续传与失败只重传单片；**秒传**靠客户端先算校验和（MD5/SHA），服务端查是否已存在同内容对象。下载走 CDN + 带签名的临时 URL 控制权限与时效。

**关键参数 / 取舍**：分片大小、并发片数、预签名有效期、内容类型与 `Content-Disposition`、病毒扫描/内容审核接入点、生命周期规则（转低频/归档/删除）、**文件名绝不能直接用用户输入拼 key**（路径穿越与覆盖）。

**真实故障**：应用服务器代理上传导致大文件时超时与内存暴涨；预签名 URL 有效期过长被泄露传播；分片上传中断后未清理产生大量"碎片"占存储；直接用原始文件名作 key 导致覆盖他人文件。

**怎么验证**：`curl -I` 看 `ETag`/`Content-Length`；列未完成的 multipart 上传；构造超大/超多片/重复秒传测试；检查生命周期规则是否真按预期转储。

---

## §5 操作系统、容器与编排：现场取证的基础

### 5.1 进程 / 线程 / 协程与 IO 多路复用

**解决什么**：为什么高并发服务不能"一个请求一个线程"，以及 `epoll` 到底省了什么。

**机制原理**：线程由内核调度，**上下文切换**要保存/恢复寄存器与内核栈，且线程栈默认占 MB 级内存；万级连接下线程模型直接撑不住。**IO 多路复用**（select → poll → **epoll**）让少量线程监听大量 fd：内核维护就绪事件队列，应用只对"真正可读/可写"的 fd 做 IO。epoll 的**边缘触发（ET）必须一次读干净**并配非阻塞 fd，水平触发（LT）更宽容。**协程**把调度搬到用户态，切换只存少量寄存器，且遇到 IO 自动让出——这就是 `async/await`、Go goroutine 系列模型的共同底座。

**配套机制**：**零拷贝** `sendfile` / `mmap` 让文件数据从内核页缓存直接送网卡，跳过"内核 → 用户 → 内核"两次拷贝（静态文件服务、Kafka 顺序读都用得上）。

**关键参数 / 取舍**：线程池大小（CPU 密集 ≈ 核数；IO 密集可更大但要看等待比）、`ulimit -n`（fd 上限）、epoll 事件数组大小、是否 `TCP_NODELAY`。

**真实故障**：`too many open files`（fd 泄漏或上限过低）；CPU 高但吞吐低（**上下文切换过多**，`vmstat` 的 `cs` 列暴涨）；同步阻塞调用占满线程池 → 新请求排队（表现为 P99 陡增而 QPS 不变）。

**怎么验证**：`vmstat 1` 看 `cs`（上下文切换）、`r`（运行队列）、`us/sy/wa/i d`；`pidstat -w -p PID 1` 看自愿/非自愿切换；`ls /proc/PID/fd | wc -l` 看 fd 数；`strace -c -p PID` 统计系统调用。

### 5.2 现场取证命令集（先保现场，再重启）

**解决什么**：线上出问题时，**重启会抹掉证据**。按固定顺序取证。

| 想判断 | 命令 | 看什么 |
|---|---|---|
| CPU / 负载 / 切换 | `top -H`、`vmstat 1`、`pidstat -u 1` | `load` 与 CPU 是否背离；`%wa` 高=等 IO；`%sy` 高=内核/系统调用多 |
| 哪个线程在烧 | `top -H -p PID` → `printf '%x\n' TID` → `jstack`/`dotnet-dump` | 把十进制 TID 转十六进制与栈里 nid 对上 |
| 内存 / OOM | `free -m`、`pmap -x PID`、`dmesg -T \| grep -i oom` | 是否被 OOM Killer 杀；swap 使用 |
| 磁盘 IO | `iostat -x 1`、`iotop` | `%util` 接近 100、await 高 |
| 连接 / 端口 | `ss -antp`、`ss -s`、`netstat -s \| grep -i overflow` | 状态分布、`CLOSE_WAIT`、`SYN` 队列溢出 |
| 网络包 | `tcpdump -i any -nn host X -w /tmp/cap.pcap` | 重传、RST、握手 RTT |
| 系统调用 | `strace -f -p PID -e trace=network,open` | 卡在哪个 fd / 哪个调用 |
| 容器 | `kubectl describe pod`、`kubectl logs --previous` | `Last State: Terminated (OOMKilled)`、事件与重启原因 |

> 顺序原则：**先看是 CPU / IO / 网络 / 锁 哪一类，再往下钻**；不要一上来就 dump 或重启。

### 5.3 容器本质、cgroup 与 K8s 探针

**解决什么**：环境一致、自愈、滚动发布。

**机制原理**：容器**不是轻量虚拟机**，是 **namespace（隔离视图：PID/NET/MNT/UTS…）+ cgroup（限制资源：cpu/memory/io）+ 联合文件系统（镜像分层）** 组合出的进程。所以容器共享宿主内核，"容器里看 load / 内存"可能看到的是宿主的（取决于是否 lxcfs 等）。K8s 是**声明式期望状态 + 控制器收敛**：你写"要 3 个副本"，控制器持续把实际调向期望。

三种探针职责严格不同：
- **startupProbe**：启动慢的应用给宽限期，期间禁用另两种探针。
- **livenessProbe**：判断"进程是否还活着"→ 失败**重启容器**。**绝不能查数据库等外部依赖**，否则依赖抖动会让所有实例同时重启，把局部故障放大成全站雪崩。
- **readinessProbe**：判断"能否接流量"→ 失败**从 Service 摘除**（不重启）。这里才可以查必要依赖。

**关键参数 / 取舍**：`resources.requests`（调度依据）与 `limits`（**内存超限 = OOMKill，CPU 超限 = 限流不杀**）、`initialDelaySeconds` / `periodSeconds` / `failureThreshold`、`terminationGracePeriodSeconds`（要大于最长在途请求）、`maxSurge` / `maxUnavailable`、`PodDisruptionBudget`。

**真实故障**：**liveness 查数据库 → 依赖抖动 → 全实例重启 → 雪崩**（最经典的配错）；`memory limit` 设成与 JVM/GC 堆不匹配，被 OOMKill 但应用日志无异常；滚动更新时旧 Pod 一收到 `SIGTERM` 就立刻退出，在途请求 502（没做优雅停机 / 没配 preStop 等待端点摘除）；`requests` 设得远大于实际用量导致节点资源碎片、调度失败。

**怎么验证**：`kubectl describe pod` 看 `Last State` 与 Events；`kubectl top pod/node`；`kubectl get endpoints` 观察发布期间端点摘除顺序；发布时持续打流量看是否出现 502 尖刺；主动做一次 liveness 依赖故障注入，确认**只有 readiness 变红、没有 Pod 重启**。

---

## 6. 这一层的通用判断法

遇到"偶发慢 / 偶发 502 / 发布时抖动"，按这条链定位，别猜：

```text
是全网还是单实例？  → 网关/负载均衡/证书/DNS/CDN
   ↓ 单实例
是连接层还是处理层？ → ss 状态分布、TIME_WAIT/CLOSE_WAIT、池耗尽
   ↓ 处理层
是 CPU / IO / 锁 / 依赖？ → vmstat、iostat、线程栈、tracing
   ↓ 依赖
是缓存 / MQ / DB / 第三方？ → 命中率与 lag、慢查询与执行计划、超时预算
   ↓ 变更引起
回滚 → 核对配置与参数 → 复盘写入 runbook
```

把「参数怎么定、配错会怎样、怎么验证」三件事对上，才算真的懂这一层；只会说"可能是网络问题"仍停在猜。

**交叉索引**：全集目录 [15](15-backend-complete-map.md) 域 2/7/8/14；机制侧 [14](14-enterprise-tech-deep-dive.md) §B/§D/§F/§H；工程基础 [17](17-engineering-fundamentals.md)；排障 SOP [11](11-on-the-job-playbook.md)。
