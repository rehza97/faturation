from fastapi import APIRouter, HTTPException

router = APIRouter(prefix='/sync', tags=['sync'])


@router.get('')
async def list_sync():
    raise HTTPException(501, 'not implemented (P6)')
