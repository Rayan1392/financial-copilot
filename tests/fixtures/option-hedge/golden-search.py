ft,fe,tau=0.001,0.0005,0.005
z=1000;Q=1_875_000;S=1600;cap=Q//z
puts={'P1':(1500,[(40,1000),(45,2000)]),'P2':(1700,[(135,800),(150,2000)]),'P3':(1300,[(8,5000)])}
def F(K): return K*(1-fe-tau)
def cost(levels,n):
    c=0;r=n
    for p,v in levels:
        t=min(r,v);c+=p*(1+ft)*t*z;r-=t
    assert r==0;return c
def maxn(levels): return sum(v for p,v in levels)
def ben(j,n): K,l=puts[j];return n*z*F(K)-cost(l,n)
pre={j:[ben(j,n) for n in range(maxn(puts[j][1])+1)] for j in puts}
pc={j:[cost(puts[j][1],n) for n in range(maxn(puts[j][1])+1)] for j in puts}
def L(X,b): return Q*X-b
# max protection
best=None
for n2 in range(0,min(cap,2800)+1):
  for n1 in range(0,min(cap-n2,3000)+1):
    n3=min(cap-n2-n1,5000)
    b=pre['P2'][n2]+pre['P1'][n1]+pre['P3'][n3]
    c=pc['P2'][n2]+pc['P1'][n1]+pc['P3'][n3]
    if best is None or b>best[0]+1e-6 or (abs(b-best[0])<1e-6 and c<best[1]): best=(b,c,n1,n2,n3)
print('maxprot',best, 'L_S',L(S,best[0]),'L_E1400',L(1400,best[0]))
def mincost_for(target):
  bb=None
  for n2 in range(0,min(cap,2800)+1):
    for n1 in range(0,min(cap-n2,3000)+1):
      base=pre['P2'][n2]+pre['P1'][n1]; bc=pc['P2'][n2]+pc['P1'][n1]
      need=target-base; room=min(cap-n2-n1,5000)
      if need<=0: n3=0
      else:
        per=z*F(1300)-8*(1+ft)*z
        import math; n3=math.ceil(need/per-1e-9)
        if n3>room: continue
      c=bc+pc['P3'][n3]
      if bb is None or c<bb[0]-1e-6: bb=(c,n1,n2,n3,base+pre['P3'][n3])
  return bb
for X,lab in ((1400,'zero-loss E1400'),):
  r=mincost_for(Q*X);print(lab,r,'L',L(X,r[4]))
for t in (0.10,0.20,0.30):
  r=mincost_for(Q*S*(1-t));print('limit',t,r,'L_S',L(S,r[4]),L(S,r[4])/(Q*S))
# budget 50M max benefit
bb=None
for n2 in range(0,min(cap,2800)+1):
  for n1 in range(0,min(cap-n2,3000)+1):
    c0=pc['P2'][n2]+pc['P1'][n1]
    if c0>50_000_000: continue
    room=min(cap-n2-n1,5000); n3=min(room,int((50_000_000-c0)//(8*(1+ft)*z)))
    b=pre['P2'][n2]+pre['P1'][n1]+pre['P3'][n3]
    if bb is None or b>bb[0]+1e-6: bb=(b,c0+pc['P3'][n3],n1,n2,n3)
print('budget50M',bb,'L_S',L(S,bb[0]),L(S,bb[0])/(Q*S))
from fractions import Fraction as Fr
ft,fe,tau=Fr(1,1000),Fr(5,10000),Fr(5,1000)
def e(K,p): return K*(1-fe-tau)-p*(1+ft)
# Chain 3: A size 1000 K1500 ask 40 depth 3000; D size 1250 (adjusted) K 1560 ask 52 depth 3000
Q=1_875_500
A=(1000,e(1500,40),40); D=(1250,e(1560,52),52)
print(float(A[1]),float(D[1]))
# greedy by e
items=sorted([A,D],key=lambda x:-x[1]); cap=Q; sol=[];
for z,ee,p in items:
    n=min(3000,cap//z); sol.append((z,n)); cap-=n*z
gb=sum(n*z*(dict(((A[0],A[1]),(D[0],D[1])))[z]) for z,n in sol)
best=max(((nd*1250*D[1]+na*1000*A[1]),nd,na) for nd in range(0,min(3000,Q//1250)+1) for na in [min(3000,(Q-nd*1250)//1000)])
print('greedy',sol,float(Q*1600-gb)); print('exact',best[1],best[2],float(Q*1600-best[0]), 'cost', float((best[1]*1250*52+best[2]*1000*40)*(1+ft)), 'covered',best[1]*1250+best[2]*1000)
from fractions import Fraction as Fr
ft,fe,tau=Fr(1,1000),Fr(5,10000),Fr(5,1000)
def F(K): return K*(1-fe-tau)
def c(p): return p*(1+ft)
Q=1_875_500;S=1600
nd,na=1498,3
C=nd*1250*c(52)+na*1000*c(40); ben=nd*1250*(F(1560)-c(52))+na*1000*(F(1500)-c(40))
print('G10 exact C',C,'L_S',Q*S-ben, float((Q*S-ben)/(Q*S)))
gC=1500*1250*c(52); gben=1500*1250*(F(1560)-c(52)); print('greedy C',gC,'L_S',Q*S-gben)
# G11: Q=1,875,000, 7 puts each depth 300 contracts, z=1000, strikes 1540..1660 step 20, ask = 0.6*max(K-1600,0)+30
Q=1_875_000; cap=1875
puts=[(K, (max(K-1600,0)+30)) for K in range(1540,1661,20)]
its=sorted([(F(K)-c(p),K,p) for K,p in puts],reverse=True)
left=cap;legs=[];ben=0;C=0
for ee,K,p in its:
    n=min(300,left); 
    if n<=0: break
    legs.append((K,p,n)); left-=n; ben+=n*1000*ee; C+=n*1000*c(p)
print('G11 legs',legs,'C',C,'L_S',Q*S-ben, float((Q*S-ben)/(Q*S)),'covered',cap-left)
for ee,K,p in its: print(K,p,float(ee))
