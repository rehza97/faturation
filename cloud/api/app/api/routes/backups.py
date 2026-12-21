from fastapi import APIRouter, HTTPException

router = APIRouter(prefix='/backups', tags=['backups'])


@router.get('')
async def list_backups():
    raise HTTPException(501, 'not implemented (P6)')
