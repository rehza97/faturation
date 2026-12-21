from fastapi import APIRouter, HTTPException

router = APIRouter(prefix='/restores', tags=['restores'])


@router.get('')
async def list_restores():
    raise HTTPException(501, 'not implemented (P6)')
